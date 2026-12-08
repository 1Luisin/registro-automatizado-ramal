namespace SCMJF.Telefonia.Infrastructure.Oracle;

public interface IOracleServiceOrderWriter
{
    Task<OracleServiceOrderWriteResult> WriteAsync(
        string dataSource,
        string userId,
        string password,
        OracleServiceOrderRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record OracleServiceOrderRequest(
    string RegistrationCode,
    int SectorCode,
    int LocalityCode,
    int OfficeCode,
    string OperatorUserCode,
    string Report,
    string AttendanceType,
    string PerformedService,
    string RemoteExtension,
    DateTime RequestedLocal,
    DateTime CompletedLocal);

public sealed record OracleServiceOrderWriteResult(
    long ServiceOrderId,
    long ServiceItemId,
    bool AlreadyExisted);

public sealed class OracleServiceOrderValidationException(string message) : InvalidOperationException(message);

public static class OracleTelephoneServiceOrderRules
{
    public const int OrderTypeCode = 479;
    public const string OrderTypeLabel = "479 - TI - ATENDIMENTO TELEFÔNICO";
    public const int ServiceItemCode = 1455;
    public const string ServiceItemLabel = "1455 - TI - TRIAGEM";
}

