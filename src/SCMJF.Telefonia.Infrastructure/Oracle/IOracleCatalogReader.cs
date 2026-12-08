namespace SCMJF.Telefonia.Infrastructure.Oracle;

public interface IOracleCatalogReader
{
    Task<OracleCatalogSnapshot> ReadAsync(
        string dataSource,
        string userId,
        string password,
        CancellationToken cancellationToken = default);
}

public sealed record OracleCatalogSnapshot(
    IReadOnlyList<string> Registrations,
    IReadOnlyList<string> Sectors,
    IReadOnlyList<OracleLocalityOption> Localities);

public sealed record OracleLocalityOption(
    int Code,
    string Description,
    int SectorCode)
{
    public string Label => $"{Code} - {Description}";
}

public static class OracleCatalogCredentials
{
    public const string PasswordSecretKey = "oracle/catalog-password";
}
