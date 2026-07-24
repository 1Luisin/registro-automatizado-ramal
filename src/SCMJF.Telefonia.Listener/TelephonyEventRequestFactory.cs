using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace SCMJF.Telefonia.Listener;

internal static class TelephonyEventRequestFactory
{
    internal const string RedactedValue = "[REDACTED]";

    private static readonly HashSet<string> SupportedParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "evento",
        "mac",
        "ip_tel",
        "modelo",
        "firmware",
        "ramal_local",
        "local",
        "remote",
        "nome_remoto",
        "call_id",
        "caller_id",
        "numero_chamado",
        "token"
    };

    public static IncomingTelephonyEvent Create(
        IQueryCollection query,
        DateTimeOffset receivedAtUtc,
        string remoteIp)
    {
        var rawEventName = FirstValue(query, "evento")?.Trim() ?? string.Empty;
        var parameters = CopyParameters(query, includeOnlyAdditional: false);
        var additionalParameters = CopyParameters(query, includeOnlyAdditional: true);

        return new IncomingTelephonyEvent
        {
            Id = Guid.NewGuid(),
            ReceivedAtUtc = receivedAtUtc.ToUniversalTime(),
            RemoteIp = remoteIp,
            RawEventName = rawEventName,
            EventName = TelephonyEventNames.Normalize(rawEventName),
            IsKnownEvent = TelephonyEventNames.IsKnown(rawEventName),
            MacAddress = FirstValue(query, "mac"),
            PhoneIp = FirstValue(query, "ip_tel"),
            Model = FirstValue(query, "modelo"),
            Firmware = FirstValue(query, "firmware"),
            LocalExtension = FirstValue(query, "ramal_local"),
            LocalUri = FirstValue(query, "local"),
            RemoteUri = FirstValue(query, "remote"),
            RemoteDisplayName = FirstValue(query, "nome_remoto"),
            CallId = FirstValue(query, "call_id"),
            CallerId = FirstValue(query, "caller_id"),
            CalledNumber = FirstValue(query, "numero_chamado"),
            QueryString = BuildSanitizedQueryString(query),
            Parameters = IncomingTelephonyEvent.AsReadOnly(parameters),
            AdditionalParameters = IncomingTelephonyEvent.AsReadOnly(additionalParameters)
        };
    }

    private static Dictionary<string, IReadOnlyList<string>> CopyParameters(
        IQueryCollection query,
        bool includeOnlyAdditional)
    {
        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var parameter in query)
        {
            if (includeOnlyAdditional && SupportedParameters.Contains(parameter.Key))
            {
                continue;
            }

            var isSensitive = IsSensitive(parameter.Key);
            values[parameter.Key] = parameter.Value
                .Select(value => isSensitive ? RedactedValue : value ?? string.Empty)
                .ToArray();
        }

        return values;
    }

    private static string BuildSanitizedQueryString(IQueryCollection query)
    {
        var builder = new QueryBuilder();

        foreach (var parameter in query)
        {
            var values = parameter.Value.Count == 0
                ? new StringValues(string.Empty)
                : parameter.Value;

            foreach (var value in values)
            {
                builder.Add(parameter.Key, IsSensitive(parameter.Key) ? RedactedValue : value ?? string.Empty);
            }
        }

        return builder.ToQueryString().Value ?? string.Empty;
    }

    private static string? FirstValue(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var values) && values.Count > 0
            ? values[0]
            : null;

    private static bool IsSensitive(string parameterName) =>
        parameterName.Equals("token", StringComparison.OrdinalIgnoreCase);
}
