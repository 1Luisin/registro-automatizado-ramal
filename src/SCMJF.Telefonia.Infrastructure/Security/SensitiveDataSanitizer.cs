using System.Text.RegularExpressions;

namespace SCMJF.Telefonia.Infrastructure.Security;

public static partial class SensitiveDataSanitizer
{
    private const string Redacted = "[REDACTED]";

    public static string? Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var sanitized = AuthorizationHeaderRegex().Replace(value, "$1" + Redacted);
        sanitized = SecretAssignmentRegex().Replace(sanitized, "$1" + Redacted);
        return sanitized;
    }

    public static string SanitizeException(Exception exception)
        => Sanitize(exception.Message) ?? "Falha sem detalhes.";

    [GeneratedRegex("(?i)(Authorization\\s*[:=]\\s*)(?:Basic|Digest|Bearer)?\\s*[^\\s,;]+")]
    private static partial Regex AuthorizationHeaderRegex();

    [GeneratedRegex("(?i)((?:token|senha|password|secret|credential)\\s*[:=]\\s*)[^&\\s,;]+")]
    private static partial Regex SecretAssignmentRegex();
}
