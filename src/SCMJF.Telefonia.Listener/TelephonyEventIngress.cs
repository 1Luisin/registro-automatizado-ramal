using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SCMJF.Telefonia.Listener;

public sealed partial class TelephonyEventIngress(
    IOptionsMonitor<TelephonyListenerOptions> options,
    IIncomingEventStore store,
    IIncomingEventChannel queue,
    TimeProvider timeProvider,
    ILogger<TelephonyEventIngress> logger)
{
    internal async ValueTask<TelephonyIngressResult> ReceiveAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var receivedAtUtc = timeProvider.GetUtcNow();
        var remoteAddress = context.Connection.RemoteIpAddress;
        var remoteIp = remoteAddress is null
            ? "unknown"
            : SourceIpRule.Normalize(remoteAddress).ToString();
        var currentOptions = options.CurrentValue;

        if (!IsAllowedSource(remoteAddress, currentOptions))
        {
            LogUnauthorizedSource(logger, remoteIp);
            return TelephonyIngressResult.Forbidden;
        }

        if (currentOptions.RequireToken &&
            !TokenMatches(context.Request.Query["token"].FirstOrDefault(), currentOptions.Token))
        {
            LogInvalidToken(logger, remoteIp);
            return TelephonyIngressResult.Unauthorized;
        }

        var rawEventName = context.Request.Query["evento"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(rawEventName))
        {
            return TelephonyIngressResult.Invalid("O parâmetro 'evento' é obrigatório.");
        }

        var incomingEvent = TelephonyEventRequestFactory.Create(
            context.Request.Query,
            receivedAtUtc,
            remoteIp);

        try
        {
            await store.SaveReceivedAsync(incomingEvent, cancellationToken);
            await queue.EnqueueAsync(incomingEvent, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogReceptionFailure(logger, incomingEvent.Id, exception.GetType().Name);
            return TelephonyIngressResult.Unavailable;
        }

        LogEventReceived(
            logger,
            incomingEvent.EventName,
            incomingEvent.RemoteIp,
            incomingEvent.Id);

        return TelephonyIngressResult.Accepted(incomingEvent.Id, incomingEvent.EventName);
    }

    private static bool IsAllowedSource(IPAddress? remoteAddress, TelephonyListenerOptions options)
    {
        if (!options.EnforceSourceIpValidation)
        {
            return true;
        }

        return remoteAddress is not null &&
               options.AllowedSourceIps.Any(rule => SourceIpRule.Matches(remoteAddress, rule));
    }

    private static bool TokenMatches(string? suppliedToken, string? expectedToken)
    {
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedToken ?? string.Empty));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedToken ?? string.Empty));

        return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash) &
               suppliedToken is not null &
               expectedToken is not null;
    }

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "Evento recusado por IP de origem não autorizado: {RemoteIp}")]
    private static partial void LogUnauthorizedSource(ILogger logger, string remoteIp);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Warning,
        Message = "Evento recusado por token inválido a partir de {RemoteIp}")]
    private static partial void LogInvalidToken(ILogger logger, string remoteIp);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Error,
        Message = "Falha ao receber o evento {IncomingEventId}. Tipo da falha: {ExceptionType}")]
    private static partial void LogReceptionFailure(
        ILogger logger,
        Guid incomingEventId,
        string exceptionType);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Information,
        Message = "Evento {EventName} recebido de {RemoteIp} com identificador {IncomingEventId}")]
    private static partial void LogEventReceived(
        ILogger logger,
        string eventName,
        string remoteIp,
        Guid incomingEventId);
}

internal enum TelephonyIngressStatus
{
    Accepted,
    Invalid,
    Forbidden,
    Unauthorized,
    Unavailable
}

internal sealed record TelephonyIngressResult(
    TelephonyIngressStatus Status,
    Guid? IncomingEventId = null,
    string? EventName = null,
    string? Error = null)
{
    public static TelephonyIngressResult Forbidden { get; } = new(TelephonyIngressStatus.Forbidden);

    public static TelephonyIngressResult Unauthorized { get; } = new(TelephonyIngressStatus.Unauthorized);

    public static TelephonyIngressResult Unavailable { get; } = new(TelephonyIngressStatus.Unavailable);

    public static TelephonyIngressResult Invalid(string error) =>
        new(TelephonyIngressStatus.Invalid, Error: error);

    public static TelephonyIngressResult Accepted(Guid incomingEventId, string eventName) =>
        new(TelephonyIngressStatus.Accepted, incomingEventId, eventName);
}
