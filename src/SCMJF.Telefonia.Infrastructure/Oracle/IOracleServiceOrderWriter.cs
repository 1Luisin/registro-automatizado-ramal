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
    string IntegrationKey,
    string RegistrationCode,
    int SectorCode,
    int ServiceTypeCode,
    int OfficeCode,
    string OperatorUserCode,
    string Report,
    string AttendanceType,
    string? IpOrCode,
    string PerformedService,
    string RemoteExtension,
    string DeviceName,
    string Direction,
    DateTime RequestedLocal,
    DateTime CompletedLocal);

public sealed record OracleServiceOrderWriteResult(long ServiceOrderId, bool AlreadyExisted);

public sealed class OracleServiceOrderValidationException(string message) : InvalidOperationException(message);

