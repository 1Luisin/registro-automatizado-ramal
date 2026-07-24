using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Parsing;

public static class SipUriParser
{
    private static readonly IReadOnlyDictionary<string, string?> EmptyValues =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    public static ParsedSipAddress? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var raw = value;
        var candidate = ExtractAddress(value.Trim());
        if (candidate.Length == 0)
        {
            return null;
        }

        string? scheme = null;
        if (candidate.StartsWith("sip:", StringComparison.OrdinalIgnoreCase))
        {
            scheme = "sip";
            candidate = candidate[4..];
        }
        else if (candidate.StartsWith("sips:", StringComparison.OrdinalIgnoreCase))
        {
            scheme = "sips";
            candidate = candidate[5..];
        }

        if (scheme is null)
        {
            return new ParsedSipAddress(
                raw,
                null,
                Decode(candidate.Trim()),
                null,
                null,
                EmptyValues,
                EmptyValues);
        }

        var headers = EmptyValues;
        var headerSeparator = candidate.IndexOf('?');
        if (headerSeparator >= 0)
        {
            headers = ParsePairs(candidate[(headerSeparator + 1)..], '&');
            candidate = candidate[..headerSeparator];
        }

        string? user = null;
        string? host = null;
        int? port = null;
        var parameters = EmptyValues;

        var atSign = candidate.LastIndexOf('@');
        if (atSign >= 0)
        {
            var userInfo = candidate[..atSign];
            var passwordSeparator = userInfo.IndexOf(':');
            if (passwordSeparator >= 0)
            {
                userInfo = userInfo[..passwordSeparator];
            }

            var userParameterSeparator = userInfo.IndexOf(';');
            if (userParameterSeparator >= 0)
            {
                userInfo = userInfo[..userParameterSeparator];
            }

            user = NullIfWhiteSpace(Decode(userInfo));
            candidate = candidate[(atSign + 1)..];
        }
        else if (!LooksLikeHost(candidate))
        {
            user = NullIfWhiteSpace(Decode(candidate));
            candidate = string.Empty;
        }

        var parameterSeparator = candidate.IndexOf(';');
        if (parameterSeparator >= 0)
        {
            parameters = ParsePairs(candidate[(parameterSeparator + 1)..], ';');
            candidate = candidate[..parameterSeparator];
        }

        ParseHostAndPort(candidate, out host, out port);

        return new ParsedSipAddress(raw, scheme, user, host, port, parameters, headers);
    }

    public static string? ExtractUser(string? value) => Parse(value)?.User;

    private static string ExtractAddress(string value)
    {
        var openingBracket = value.IndexOf('<');
        var closingBracket = value.LastIndexOf('>');
        if (openingBracket >= 0 && closingBracket > openingBracket)
        {
            return value[(openingBracket + 1)..closingBracket].Trim();
        }

        return value.Trim(' ', '"', '\'');
    }

    private static bool LooksLikeHost(string value)
    {
        if (value.StartsWith('['))
        {
            return true;
        }

        return value.Contains('.') || value.Contains(':');
    }

    private static void ParseHostAndPort(string value, out string? host, out int? port)
    {
        host = null;
        port = null;
        value = value.Trim();
        if (value.Length == 0)
        {
            return;
        }

        if (value[0] == '[')
        {
            var bracket = value.IndexOf(']');
            if (bracket > 0)
            {
                host = Decode(value[1..bracket]);
                if (bracket + 2 < value.Length &&
                    value[bracket + 1] == ':' &&
                    int.TryParse(value[(bracket + 2)..], out var ipv6Port))
                {
                    port = ipv6Port;
                }

                return;
            }
        }

        var lastColon = value.LastIndexOf(':');
        if (lastColon > 0 && value.IndexOf(':') == lastColon &&
            int.TryParse(value[(lastColon + 1)..], out var parsedPort))
        {
            host = NullIfWhiteSpace(Decode(value[..lastColon]));
            port = parsedPort;
            return;
        }

        host = NullIfWhiteSpace(Decode(value));
    }

    private static Dictionary<string, string?> ParsePairs(string value, char separator)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in value.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=');
            var key = Decode(equals < 0 ? part : part[..equals]).Trim();
            if (key.Length == 0)
            {
                continue;
            }

            result[key] = equals < 0 ? null : Decode(part[(equals + 1)..]);
        }

        return result;
    }

    private static string Decode(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return value;
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
