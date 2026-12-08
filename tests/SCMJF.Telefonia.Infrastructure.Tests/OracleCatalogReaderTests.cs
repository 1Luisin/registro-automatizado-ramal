using SCMJF.Telefonia.Infrastructure.Oracle;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class OracleCatalogReaderTests
{
    [Fact]
    public void CatalogQueriesAreRestrictedToExpectedReadOnlyTables()
    {
        AssertReadOnlySelect(OracleCatalogReader.RegistrationsSql, "dbasgu.usuarios");
        AssertReadOnlySelect(OracleCatalogReader.SectorsSql, "dbamv.setor");
        AssertReadOnlySelect(OracleCatalogReader.LocalitiesSql, "dbamv.localidade");
    }

    [Fact]
    public void RegistrationQueryFiltersInactiveUsers()
    {
        Assert.Contains("sn_ativo = 'S'", OracleCatalogReader.RegistrationsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_usuario", OracleCatalogReader.RegistrationsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nm_usuario", OracleCatalogReader.RegistrationsSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LocalityQueryReturnsCodeDescriptionAndSectorRelationship()
    {
        Assert.Contains("cd_localidade", OracleCatalogReader.LocalitiesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ds_localidade", OracleCatalogReader.LocalitiesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_setor", OracleCatalogReader.LocalitiesSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(":office_code", OracleCatalogReader.LocalitiesSql, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertReadOnlySelect(string sql, string expectedTable)
    {
        var normalized = sql.Trim();
        Assert.StartsWith("select", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedTable, normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("insert", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("update", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("delete", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("merge", normalized, StringComparison.OrdinalIgnoreCase);
    }
}
