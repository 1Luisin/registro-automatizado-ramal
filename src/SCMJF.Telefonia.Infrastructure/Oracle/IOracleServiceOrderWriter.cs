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
    int ServiceCode,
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

