using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Parsing;

namespace SCMJF.Telefonia.Core.Services;

public sealed class YealinkActionUrlGenerator
{
    private static readonly TelephonyEventType[] SupportedEvents =
    {
        TelephonyEventType.Incoming,
        TelephonyEventType.Outgoing,
        TelephonyEventType.Established,
        TelephonyEventType.Terminated,
        TelephonyEventType.Missed,
        TelephonyEventType.Rejected,
        TelephonyEventType.CancelOut,
        TelephonyEventType.RemoteBusy,
        TelephonyEventType.RemoteCanceled,
        TelephonyEventType.Hold,
        TelephonyEventType.Unhold,
        TelephonyEventType.Transfer,
        TelephonyEventType.BlindTransfer,
        TelephonyEventType.AttendedTransfer,
        TelephonyEventType.TransferFailed,
        TelephonyEventType.TransferFinished,
        TelephonyEventType.ForwardIncoming,
        TelephonyEventType.AnswerNewIncoming,
        TelephonyEventType.PhoneStarted,
        TelephonyEventType.Registered,
        TelephonyEventType.Unregistered,
        TelephonyEventType.RegisterFailed,
        TelephonyEventType.IpChanged,
        TelephonyEventType.AutopFinished
    };

    private readonly string _baseUrl;
    private readonly string? _token;

    public YealinkActionUrlGenerator(string receiverBaseUrl, string? token = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(receiverBaseUrl);
        if (!Uri.TryCreate(receiverBaseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("A URL do receptor deve ser uma URL HTTP ou HTTPS absoluta.", nameof(receiverBaseUrl));
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("A URL do receptor não pode conter fragmento.", nameof(receiverBaseUrl));
        }

        _baseUrl = receiverBaseUrl.TrimEnd('?', '&');
        _token = string.IsNullOrWhiteSpace(token) ? null : token;
    }

    public YealinkActionUrlGenerator(string receiverIp, int port, string? token = null)
        : this(CreateBaseUrl(receiverIp, port), token)
    {
    }

    public string Generate(TelephonyEventType eventType, bool includeToken = false)
    {
        if (!SupportedEvents.Contains(eventType))
        {
            throw new ArgumentOutOfRangeException(nameof(eventType), "Evento sem Action URL Yealink configurável.");
        }

        if (includeToken && _token is null)
        {
            throw new InvalidOperationException("Um token deve ser configurado para gerar URLs com token.");
        }

        var query = BuildParameters(eventType).ToList();
        if (includeToken)
        {
            query.Add(new KeyValuePair<string, string>("token", Uri.EscapeDataString(_token!)));
        }

        var separator = _baseUrl.Contains('?') ? '&' : '?';
        return $"{_baseUrl}{separator}{string.Join('&', query.Select(item => $"{item.Key}={item.Value}"))}";
    }

    public IReadOnlyDictionary<TelephonyEventType, string> GenerateAll(bool includeToken = false) =>
        SupportedEvents.ToDictionary(eventType => eventType, eventType => Generate(eventType, includeToken));

    private static IEnumerable<KeyValuePair<string, string>> BuildParameters(TelephonyEventType eventType)
    {
        yield return Pair("evento", TelephonyEventParser.ToActionUrlName(eventType));
        yield return Pair("mac", "$mac");

        if (eventType == TelephonyEventType.Incoming)
        {
            yield return Pair("ip_tel", "$ip");
            yield return Pair("modelo", "$model");
            yield return Pair("firmware", "$firmware");
            yield return Pair("ramal_local", "$active_user");
            yield return Pair("local", "$local");
            yield return Pair("remote", "$remote");
            yield return Pair("nome_remoto", "$display_remote");
            yield return Pair("call_id", "$call_id");
            yield return Pair("caller_id", "$callerID");
            yield break;
        }

        if (eventType == TelephonyEventType.Outgoing)
        {
            yield return Pair("ramal_local", "$active_user");
            yield return Pair("local", "$local");
            yield return Pair("remote", "$remote");
            yield return Pair("nome_remoto", "$display_remote");
            yield return Pair("numero_chamado", "$calledNumber");
            yield return Pair("call_id", "$call_id");
            yield break;
        }

        if (eventType is >= TelephonyEventType.Established and <= TelephonyEventType.AnswerNewIncoming)
        {
            yield return Pair("ramal_local", "$active_user");
            yield return Pair("local", "$local");
            yield return Pair("remote", "$remote");
            yield return Pair("nome_remoto", "$display_remote");
            yield return Pair("call_id", "$call_id");
            yield break;
        }

        yield return Pair("ip_tel", "$ip");
        yield return Pair("modelo", "$model");
        yield return Pair("firmware", "$firmware");
        yield return Pair("ramal_local", "$active_user");
    }

    private static KeyValuePair<string, string> Pair(string key, string value) => new(key, value);

    private static string CreateBaseUrl(string receiverIp, int port)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(receiverIp);
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        var host = receiverIp.Contains(':') && !receiverIp.StartsWith('[')
            ? $"[{receiverIp}]"
            : receiverIp;
        return $"http://{host}:{port}/api/telefonia/evento";
    }
}
