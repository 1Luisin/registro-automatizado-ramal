using SCMJF.Telefonia.Infrastructure.Oracle;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class OracleServiceOrderWriterTests
{
    [Fact]
    public void InsertUsesSequenceReturningAndIntegrationKey()
    {
        Assert.Contains("dbamv.seq_os.nextval", OracleServiceOrderWriter.InsertSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("returning cd_os", OracleServiceOrderWriter.InsertSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cd_os_integra", OracleServiceOrderWriter.InsertSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(":generated_service_order_id", OracleServiceOrderWriter.InsertSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExistingOrderLookupMakesRetriesIdempotent()
    {
        Assert.Contains("where cd_os_integra = :integration_key", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("rownum = 1", OracleServiceOrderWriter.ExistingOrderSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ObservationContainsTelephoneAndRemoteAssistanceContext()
    {
        var request = CreateRequest();

        var observation = OracleServiceOrderWriter.BuildObservation(request);

        Assert.Contains("RELATO:", observation, StringComparison.Ordinal);
        Assert.Contains("ATENDIMENTO: ANYDESK", observation, StringComparison.Ordinal);
        Assert.Contains("IP/CÓDIGO: 123.456", observation, StringComparison.Ordinal);
        Assert.Contains("CALL-ID LOCAL: SCMJF:abc", observation, StringComparison.Ordinal);
        Assert.Contains("DISPOSITIVO: Yealink STJF-2199", observation, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("12 - TECNOLOGIA", 12)]
    [InlineData("479 - TI - ATENDIMENTO TELEFONICO", 479)]
    public void NumericCodesAreParsedFromCatalogLabels(string value, int expected)
        => Assert.Equal(expected, OracleServiceOrderSynchronizer.ParseNumericCode(value, "teste"));

    [Theory]
    [InlineData("f19033", "F19033")]
    [InlineData("DOMINIO\\f19033", "F19033")]
    public void OperatorIsNormalizedToOracleUser(string value, string expected)
        => Assert.Equal(expected, OracleServiceOrderSynchronizer.NormalizeOperator(value));

    private static OracleServiceOrderRequest CreateRequest() => new(
        "SCMJF:abc",
        "F19033",
        12,
        479,
        29,
        "F19033",
        "Usuário sem acesso",
        "ANYDESK",
        "123.456",
        "Acesso restabelecido",
        "2197",
        "Yealink STJF-2199",
        "Recebida",
        new DateTime(2026, 12, 4, 10, 0, 0),
        new DateTime(2026, 12, 4, 10, 5, 0));
}
