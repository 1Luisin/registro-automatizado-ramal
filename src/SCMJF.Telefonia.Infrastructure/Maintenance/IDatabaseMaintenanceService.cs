namespace SCMJF.Telefonia.Infrastructure.Maintenance;

public sealed record IntegrityCheckResult(bool IsValid, string Message);

public interface IDatabaseMaintenanceService
{
    Task<string> CreateBackupAsync(CancellationToken cancellationToken = default);
    Task<IntegrityCheckResult> CheckIntegrityAsync(CancellationToken cancellationToken = default);
    Task PrepareRestoreAsync(string backupPath, bool confirmed, CancellationToken cancellationToken = default);
    Task<bool> ApplyPendingRestoreAsync(CancellationToken cancellationToken = default);
    Task<int> ApplyRetentionAsync(int retentionDays, CancellationToken cancellationToken = default);
}
