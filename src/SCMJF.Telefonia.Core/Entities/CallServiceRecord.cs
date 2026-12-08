namespace SCMJF.Telefonia.Core.Entities;

public sealed class CallServiceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CallId { get; set; }
    public string Registration { get; set; } = string.Empty;
    public string Sector { get; set; } = string.Empty;
    public string AttendanceType { get; set; } = string.Empty;
    public string? IpOrCode { get; set; }
    public string Report { get; set; } = string.Empty;
    public string Locality { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public string PerformedService { get; set; } = string.Empty;
    public string OracleSyncStatus { get; set; } = OracleServiceOrderSyncStatuses.NotRequested;
    public string? OracleIntegrationKey { get; set; }
    public long? OracleServiceOrderId { get; set; }
    public long? OracleServiceItemId { get; set; }
    public string? OracleOperatorUser { get; set; }
    public string? OracleSyncError { get; set; }
    public int OracleSyncAttemptCount { get; set; }
    public DateTimeOffset? OracleSyncAttemptedAtUtc { get; set; }
    public DateTimeOffset? OracleSyncedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public static class OracleServiceOrderSyncStatuses
{
    public const string NotRequested = "NotRequested";
    public const string Pending = "Pending";
    public const string Synchronized = "Synchronized";
    public const string Rejected = "Rejected";
}
