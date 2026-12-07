namespace SCMJF.Telefonia.Infrastructure.Oracle;

public interface IOracleServiceOrderSynchronizer
{
    Task<OracleServiceOrderSyncResult> SynchronizeAsync(
        Guid callServiceRecordId,
        CancellationToken cancellationToken = default);
}

public sealed record OracleServiceOrderSyncResult(
    string Status,
    long? ServiceOrderId = null,
    string? Message = null,
    long? ServiceItemId = null);

