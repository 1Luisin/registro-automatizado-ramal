using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class SensitiveDataSanitizerTests
{
    [Fact]
    public void SanitizeRedactsAuthorizationAndSecretAssignments()
    {
        const string message =
            "Falha Authorization: Bearer bearer-value; password=hunter2&token=query-token, credential=device-secret";

        var sanitized = SensitiveDataSanitizer.Sanitize(message);

        Assert.NotNull(sanitized);
        Assert.Contains("Falha", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("bearer-value", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("query-token", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("device-secret", sanitized, StringComparison.Ordinal);
        Assert.Equal(4, CountOccurrences(sanitized, "[REDACTED]"));
    }

    [Fact]
    public void SanitizeExceptionDoesNotExposeSecretFromExceptionMessage()
    {
        var exception = new InvalidOperationException("senha=segredo-real; detalhe permitido");

        var sanitized = SensitiveDataSanitizer.SanitizeException(exception);

        Assert.DoesNotContain("segredo-real", sanitized, StringComparison.Ordinal);
        Assert.Contains("detalhe permitido", sanitized, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", sanitized, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string value, string search)
    {
        var count = 0;
        var offset = 0;
        while ((offset = value.IndexOf(search, offset, StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += search.Length;
        }

        return count;
    }
}
