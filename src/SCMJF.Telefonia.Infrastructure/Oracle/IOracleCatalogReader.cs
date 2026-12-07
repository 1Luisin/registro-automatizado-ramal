namespace SCMJF.Telefonia.Infrastructure.Oracle;

public interface IOracleCatalogReader
{
    Task<OracleCatalogSnapshot> ReadAsync(
        string dataSource,
        string userId,
        string password,
        int officeCode,
        CancellationToken cancellationToken = default);
}

public sealed record OracleCatalogSnapshot(
    IReadOnlyList<string> Registrations,
    IReadOnlyList<string> Sectors,
    IReadOnlyList<string> Services);

public static class OracleCatalogCredentials
{
    public const string PasswordSecretKey = "oracle/catalog-password";
}
