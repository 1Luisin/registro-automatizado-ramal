using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Yealink;

public sealed class YealinkCommandService(
    IDeviceRepository devices,
    IYealinkCredentialStore credentials,
    ICommandAuditRepository audits,
    TimeProvider timeProvider,
    ILogger<YealinkCommandService> logger) : IYealinkCommandService, IDisposable
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan WarmUpTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CommandQueueTimeout = TimeSpan.FromSeconds(1);
    private const string WarmUpCommand = "SCMJF_WARMUP";
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _deviceLocks = new();
    private readonly ConcurrentDictionary<Guid, ClientHolder> _clients = new();

    public async Task WarmUpAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        try
        {
            var device = await devices.GetByIdAsync(deviceId, cancellationToken).ConfigureAwait(false);
            if (device is null || !device.IsEnabled ||
                !IPAddress.TryParse(device.IpAddress, out var phoneAddress))
            {
                return;
            }

            var credential = await credentials.GetAsync(device.Id, cancellationToken).ConfigureAwait(false);
            if (credential is null)
            {
                return;
            }

            var holder = GetOrCreateClient(device.Id, credential);
            await holder.WarmUpAsync(BuildCommandUri(phoneAddress, WarmUpCommand), WarmUpTimeout, cancellationToken)
                .ConfigureAwait(false);
            logger.LogDebug("Canal autenticado preparado para o telefone {DeviceId}", deviceId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("Preparação do canal do telefone {DeviceId} excedeu o tempo limite", deviceId);
        }
        catch (HttpRequestException exception)
        {
            logger.LogDebug(
                "Canal do telefone {DeviceId} ainda não está acessível: {Error}",
                deviceId,
                SensitiveDataSanitizer.SanitizeException(exception));
        }
    }

    public async Task<YealinkCommandResult> SendAsync(YealinkCommandRequest request, CancellationToken cancellationToken = default)
    {
        var gate = _deviceLocks.GetOrAdd(request.DeviceId, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(CommandQueueTimeout, cancellationToken).ConfigureAwait(false))
        {
            return new YealinkCommandResult(
                false,
                null,
                "Já existe um comando em andamento para este telefone. Aguarde a resposta antes de tentar novamente.",
                CommandQueueTimeout);
        }

        var started = Stopwatch.GetTimestamp();
        var audit = new CommandAudit
        {
            Id = Guid.NewGuid(),
            DeviceId = request.DeviceId,
            CallId = request.CallId,
            CommandType = request.CommandType,
            CommandValue = request.CommandValue,
            RequestedAtUtc = timeProvider.GetUtcNow()
        };

        try
        {
            await audits.AddAsync(audit, cancellationToken).ConfigureAwait(false);
            var device = await devices.GetByIdAsync(request.DeviceId, cancellationToken).ConfigureAwait(false);
            if (device is null || !device.IsEnabled)
            {
                return await FinishAsync(audit, false, null, "Telefone não encontrado ou desativado.", started, false, cancellationToken);
            }

            if (!IPAddress.TryParse(device.IpAddress, out var phoneAddress))
            {
                return await FinishAsync(audit, false, null, "O IP cadastrado para o telefone é inválido.", started, false, cancellationToken);
            }

            var credential = await credentials.GetAsync(device.Id, cancellationToken).ConfigureAwait(false);
            if (credential is null)
            {
                return await FinishAsync(audit, false, null, "Cadastre a credencial administrativa do Yealink antes de enviar comandos.", started, false, cancellationToken);
            }

            var client = GetOrCreateClient(device.Id, credential).Client;
            var uri = BuildCommandUri(phoneAddress, request.CommandValue);

            logger.LogInformation(
                "Enviando comando {CommandType} ao telefone {DeviceId}; valor {CommandValue}",
                request.CommandType, request.DeviceId, request.CommandValue);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CommandTimeout);
            using var message = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var sent = response.StatusCode == HttpStatusCode.OK;
            var physicalAuthorization = response.StatusCode == HttpStatusCode.Forbidden;
            var resultMessage = response.StatusCode switch
            {
                HttpStatusCode.OK => "Comando enviado. A confirmação definitiva virá pelo próximo evento do telefone.",
                HttpStatusCode.Unauthorized => "O telefone recusou a credencial. Atualize o usuário e a senha administrativos.",
                HttpStatusCode.Forbidden => "O telefone recusou o controle remoto. Autorize o IP deste computador em Características → Controle remoto e confirme a solicitação no visor do Yealink.",
                _ => $"O telefone respondeu HTTP {status}; o comando não foi confirmado como enviado."
            };
            return await FinishAsync(audit, sent, status, resultMessage, started, physicalAuthorization, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            DiscardClient(request.DeviceId);
            logger.LogWarning(
                "Tempo limite excedido no comando {CommandType} para o telefone {DeviceId}; a conexão será renovada",
                request.CommandType,
                request.DeviceId);
            return await FinishAsync(audit, false, null, "O telefone não respondeu em 8 segundos. Verifique a rede e tente novamente; a conexão foi renovada.", started, false, CancellationToken.None);
        }
        catch (HttpRequestException exception)
        {
            DiscardClient(request.DeviceId);
            logger.LogWarning("Falha de rede no comando {CommandType}: {Error}", request.CommandType, SensitiveDataSanitizer.SanitizeException(exception));
            return await FinishAsync(audit, false, null, "Não foi possível conectar ao telefone. Verifique se ele está ligado e acessível na rede.", started, false, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var safe = SensitiveDataSanitizer.SanitizeException(exception);
            logger.LogError("Falha sanitizada no comando {CommandType}: {Error}", request.CommandType, safe);
            return await FinishAsync(audit, false, null, $"Falha ao enviar comando: {safe}", started, false, CancellationToken.None);
        }
        finally
        {
            gate.Release();
        }
    }

    private ClientHolder GetOrCreateClient(Guid deviceId, YealinkCredential credential)
    {
        if (_clients.TryGetValue(deviceId, out var existing) && existing.Matches(credential))
        {
            return existing;
        }

        var handler = new HttpClientHandler
        {
            Credentials = new NetworkCredential(credential.UserName, credential.Password),
            PreAuthenticate = true,
            AllowAutoRedirect = false,
            UseCookies = false
        };
        var holder = new ClientHolder(credential.UserName, credential.Password, new HttpClient(handler, true) { Timeout = Timeout.InfiniteTimeSpan });
        _clients.AddOrUpdate(deviceId, holder, (_, old) =>
        {
            old.Dispose();
            return holder;
        });
        return holder;
    }

    private static Uri BuildCommandUri(IPAddress phoneAddress, string commandValue) =>
        new UriBuilder(Uri.UriSchemeHttp, phoneAddress.ToString())
        {
            Path = "/servlet",
            Query = "key=" + Uri.EscapeDataString(commandValue)
        }.Uri;

    private void DiscardClient(Guid deviceId)
    {
        if (_clients.TryRemove(deviceId, out var holder))
        {
            holder.Dispose();
        }
    }

    private async Task<YealinkCommandResult> FinishAsync(
        CommandAudit audit,
        bool sent,
        int? status,
        string message,
        long started,
        bool physicalAuthorization,
        CancellationToken cancellationToken)
    {
        var duration = Stopwatch.GetElapsedTime(started);
        audit.CompletedAtUtc = timeProvider.GetUtcNow();
        audit.HttpStatusCode = status;
        audit.Result = sent ? "Sent" : "Failed";
        audit.ErrorMessageSanitized = sent ? null : SensitiveDataSanitizer.Sanitize(message);
        try
        {
            await audits.UpdateAsync(audit, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Falha ao atualizar auditoria {AuditId}: {ExceptionType}", audit.Id, exception.GetType().Name);
        }

        logger.LogInformation(
            "Comando {CommandType} concluído com HTTP {HttpStatusCode} em {ElapsedMs} ms",
            audit.CommandType, status, duration.TotalMilliseconds);
        return new YealinkCommandResult(sent, status, message, duration, physicalAuthorization);
    }

    public void Dispose()
    {
        foreach (var holder in _clients.Values) holder.Dispose();
        foreach (var gate in _deviceLocks.Values) gate.Dispose();
    }

    private sealed class ClientHolder(
        string userName,
        string password,
        HttpClient client) : IDisposable
    {
        private readonly SemaphoreSlim _warmUpGate = new(1, 1);
        private int _isWarm;

        public HttpClient Client { get; } = client;

        public bool Matches(YealinkCredential credential) =>
            string.Equals(userName, credential.UserName, StringComparison.Ordinal) &&
            string.Equals(password, credential.Password, StringComparison.Ordinal);

        public async Task WarmUpAsync(
            Uri uri,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _isWarm) != 0)
            {
                return;
            }

            await _warmUpGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref _isWarm) != 0)
                {
                    return;
                }

                using var timeoutCancellation =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCancellation.CancelAfter(timeout);
                using var request = new HttpRequestMessage(HttpMethod.Head, uri);
                using var response = await Client.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeoutCancellation.Token)
                    .ConfigureAwait(false);
                Volatile.Write(ref _isWarm, 1);
            }
            finally
            {
                _warmUpGate.Release();
            }
        }

        public void Dispose()
        {
            _warmUpGate.Dispose();
            Client.Dispose();
        }
    }
}
