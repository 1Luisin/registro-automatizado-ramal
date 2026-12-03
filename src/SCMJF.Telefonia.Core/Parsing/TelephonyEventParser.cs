using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Parsing;

public sealed class TelephonyEventParser
{
    private static readonly HashSet<string> KnownParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "evento", "mac", "ip_tel", "modelo", "firmware", "ramal_local", "local", "remote",
        "nome_remoto", "call_id", "caller_id", "numero_chamado", "token"
    };

    private static readonly Dictionary<string, TelephonyEventType> EventTypes =
        new Dictionary<string, TelephonyEventType>(StringComparer.OrdinalIgnoreCase)
        {
            ["INCOMING"] = TelephonyEventType.Incoming,
            ["OUTGOING"] = TelephonyEventType.Outgoing,
            ["ESTABLISHED"] = TelephonyEventType.Established,
            ["TERMINATED"] = TelephonyEventType.Terminated,
            ["MISSED"] = TelephonyEventType.Missed,
            ["REJECTED"] = TelephonyEventType.Rejected,
            ["CANCEL_OUT"] = TelephonyEventType.CancelOut,
            ["REMOTE_BUSY"] = TelephonyEventType.RemoteBusy,
            ["REMOTE_CANCELED"] = TelephonyEventType.RemoteCanceled,
            ["HOLD"] = TelephonyEventType.Hold,
            ["UNHOLD"] = TelephonyEventType.Unhold,
            ["UN_HOLD"] = TelephonyEventType.Unhold,
            ["TRANSFER"] = TelephonyEventType.Transfer,
            ["BLIND_TRANSFER"] = TelephonyEventType.BlindTransfer,
            ["ATTENDED_TRANSFER"] = TelephonyEventType.AttendedTransfer,
            ["TRANSFER_FAILED"] = TelephonyEventType.TransferFailed,
            ["TRANSFER_FINISHED"] = TelephonyEventType.TransferFinished,
            ["FORWARD_INCOMING"] = TelephonyEventType.ForwardIncoming,
            ["ANSWER_NEW_INCOMING"] = TelephonyEventType.AnswerNewIncoming,
            ["PHONE_STARTED"] = TelephonyEventType.PhoneStarted,
            ["REGISTERED"] = TelephonyEventType.Registered,
            ["UNREGISTERED"] = TelephonyEventType.Unregistered,
            ["REGISTER_FAILED"] = TelephonyEventType.RegisterFailed,
            ["IP_CHANGED"] = TelephonyEventType.IpChanged,
            ["AUTOP_FINISHED"] = TelephonyEventType.AutopFinished
        };

    public ParsedTelephonyEvent Parse(
        IEnumerable<KeyValuePair<string, string?>> parameters,
        DateTimeOffset receivedAtUtc,
        string? remoteIp = null,
        string? queryString = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in parameters)
        {
            var key = pair.Key?.Trim();
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            values[key] = Clean(pair.Value);
        }

        var rawEventName = Get(values, "evento") ?? string.Empty;
        var eventType = ParseEventType(rawEventName);
        var localUri = Get(values, "local");
        var remoteUri = Get(values, "remote");
        var explicitLocalExtension = Get(values, "ramal_local");
        var calledNumber = Get(values, "numero_chamado");
        var mac = Get(values, "mac");

        var unknown = values
            .Where(pair => !KnownParameters.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

        return new ParsedTelephonyEvent
        {
            EventType = eventType,
            RawEventName = rawEventName,
            ReceivedAtUtc = receivedAtUtc.ToUniversalTime(),
            RemoteIp = Clean(remoteIp),
            QueryString = queryString,
            MacAddress = MacAddressNormalizer.NormalizeOrOriginal(mac),
            PhoneIp = Get(values, "ip_tel"),
            Model = Get(values, "modelo"),
            Firmware = Get(values, "firmware"),
            LocalExtension = explicitLocalExtension ?? SipUriParser.ExtractUser(localUri),
            RemoteExtension = SipUriParser.ExtractUser(remoteUri) ?? calledNumber,
            LocalUri = localUri,
            RemoteUri = remoteUri,
            DisplayedRemoteName = Get(values, "nome_remoto"),
            CallId = NormalizeCallId(eventType, Get(values, "call_id")),
            CallerId = Get(values, "caller_id"),
            CalledNumber = calledNumber,
            Token = Get(values, "token"),
            Parameters = values,
            UnknownParameters = unknown
        };
    }

    public ParsedTelephonyEvent ParseQueryString(
        string? queryString,
        DateTimeOffset receivedAtUtc,
        string? remoteIp = null)
    {
        var parameters = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var value = queryString?.Trim() ?? string.Empty;
        if (value.StartsWith('?'))
        {
            value = value[1..];
        }

        foreach (var part in value.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            var key = DecodeQueryComponent(equals < 0 ? part : part[..equals]).Trim();
            if (key.Length == 0)
            {
                continue;
            }

            parameters[key] = equals < 0 ? null : DecodeQueryComponent(part[(equals + 1)..]);
        }

        return Parse(parameters, receivedAtUtc, remoteIp, queryString);
    }

    public static TelephonyEventType ParseEventType(string? rawEventName)
    {
        if (string.IsNullOrWhiteSpace(rawEventName))
        {
            return TelephonyEventType.Unknown;
        }

        var normalized = NormalizeEventName(rawEventName);
        return EventTypes.TryGetValue(normalized, out var eventType)
            ? eventType
            : TelephonyEventType.Unknown;
    }

    public static string ToActionUrlName(TelephonyEventType eventType) => eventType switch
    {
        TelephonyEventType.CancelOut => "CANCEL_OUT",
        TelephonyEventType.RemoteBusy => "REMOTE_BUSY",
        TelephonyEventType.RemoteCanceled => "REMOTE_CANCELED",
        TelephonyEventType.BlindTransfer => "BLIND_TRANSFER",
        TelephonyEventType.AttendedTransfer => "ATTENDED_TRANSFER",
        TelephonyEventType.TransferFailed => "TRANSFER_FAILED",
        TelephonyEventType.TransferFinished => "TRANSFER_FINISHED",
        TelephonyEventType.ForwardIncoming => "FORWARD_INCOMING",
        TelephonyEventType.AnswerNewIncoming => "ANSWER_NEW_INCOMING",
        TelephonyEventType.PhoneStarted => "PHONE_STARTED",
        TelephonyEventType.RegisterFailed => "REGISTER_FAILED",
        TelephonyEventType.IpChanged => "IP_CHANGED",
        TelephonyEventType.AutopFinished => "AUTOP_FINISHED",
        TelephonyEventType.Unknown => "UNKNOWN",
        _ => eventType.ToString().ToUpperInvariant()
    };

    private static string NormalizeEventName(string value)
    {
        var result = new char[value.Length];
        var length = 0;
        var previousUnderscore = false;

        foreach (var character in value.Trim())
        {
            if (char.IsLetterOrDigit(character))
            {
                result[length++] = char.ToUpperInvariant(character);
                previousUnderscore = false;
            }
            else if (!previousUnderscore)
            {
                result[length++] = '_';
                previousUnderscore = true;
            }
        }

        return new string(result, 0, length).Trim('_');
    }

    private static string? Get(Dictionary<string, string?> values, string key) =>
        values.TryGetValue(key, out var value) ? value : null;

    private static string? NormalizeCallId(TelephonyEventType eventType, string? callId)
    {
        if (eventType != TelephonyEventType.Unhold ||
            string.IsNullOrEmpty(callId) ||
            callId.Length < 2 ||
            callId[^1] is not ('c' or 'C'))
        {
            return callId;
        }

        var baseCallId = callId.AsSpan(0, callId.Length - 1);
        return baseCallId.IndexOfAnyExceptInRange('0', '9') < 0
            ? baseCallId.ToString()
            : callId;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string DecodeQueryComponent(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return value.Replace('+', ' ');
        }
    }
}
