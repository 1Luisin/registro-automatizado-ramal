using SCMJF.Telefonia.Infrastructure.Oracle;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class OracleServiceOrderWriterTests
{
    [Fact]
    public void OrderInsertUsesFixedTelephoneRulesWithoutForbiddenColumns()
    {
        var sql = OracleServiceOrderWriter.InsertOrderSql;

        Assert.Contains("dbamv.seq_os.nextval", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'ATENDIMENTO TELEFONICO'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ds_observacao", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ds_servico_geral", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_tipo_os", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_localidade", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(":locality_code", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("479", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'C'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cd_os_integra", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cd_plano", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ServiceItemInsertUsesSequenceAndRequiredRelationshipFields()
    {
        var sql = OracleServiceOrderWriter.InsertServiceItemSql;

        Assert.Contains("dbamv.itsolicitacao_os", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dbamv.seq_itos.nextval", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_os", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_func", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_servico", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1455", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("hr_inicio", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("hr_final", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("vl_tempo_gasto", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("vl_tempo_gasto_min", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sn_check_list", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cd_plano", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExistingOrderLookupMatchesOrderAndChildWithoutIntegrationColumn()
    {
        Assert.Contains("join dbamv.itsolicitacao_os", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("os.cd_localidade = :locality_code", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("item.cd_servico = 1455", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("rownum = 1", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cd_os_integra", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReferenceValidationRequiresLocalityToBelongToSelectedSector()
    {
        var sql = OracleServiceOrderWriter.ValidateReferencesSql;

        Assert.Contains("localidade.cd_localidade = :locality_code", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("localidade.cd_setor = setor.cd_setor", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("servico.cd_servico = 1455", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DurationIsSplitIntoWholeHoursAndRemainingRoundedMinutes()
    {
        var start = new DateTime(2026, 12, 4, 10, 0, 0);

        var value = OracleServiceOrderWriter.CalculateSpentTime(start, start.AddMinutes(97.4));

        Assert.Equal(1, value.Hours);
        Assert.Equal(37, value.Minutes);
    }

    [Theory]
    [InlineData("12 - TECNOLOGIA", 12)]
    [InlineData("408 - ANTIGA SALA DA TECNOLOGIA", 408)]
    public void NumericCodesAreParsedFromCatalogLabels(string value, int expected)
        => Assert.Equal(expected, OracleServiceOrderSynchronizer.ParseNumericCode(value, "teste"));

    [Theory]
    [InlineData("f19033", "F19033")]
    [InlineData("DOMINIO\\f19033", "F19033")]
    public void OperatorIsNormalizedToOracleUser(string value, string expected)
        => Assert.Equal(expected, OracleServiceOrderSynchronizer.NormalizeOperator(value));
}
