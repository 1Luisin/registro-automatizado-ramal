using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Entities;

public sealed class Call
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeviceId { get; set; }
    public string CallId { get; set; } = string.Empty;
    public int CorrelationOccurrence { get; set; } = 1;
    public CallDirection Direction { get; set; }
    public CallStatus Status { get; set; } = CallStatus.Incomplete;
    public string? LocalExtension { get; set; }
    public string? RemoteExtension { get; set; }
    public string? DisplayedRemoteName { get; set; }
    public string? CallerIdRaw { get; set; }
    public string? LocalUriRaw { get; set; }
    public string? RemoteUriRaw { get; set; }
    public DateTimeOffset? StartedAtUtc { get; set; }
    public DateTimeOffset? EstablishedAtUtc { get; set; }
    public DateTimeOffset? TerminatedAtUtc { get; set; }
    public long RingDurationSeconds { get; set; }
    public long ConnectedDurationSeconds { get; set; }
    public long HoldDurationSeconds { get; set; }
    public long TalkDurationSeconds { get; set; }
    public long TotalDurationSeconds { get; set; }
    public bool WasTransferred { get; set; }
    public CallTransferType TransferType { get; set; }
    public DateTimeOffset? LastEventAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public ICollection<HoldInterval> HoldIntervals { get; set; } = new List<HoldInterval>();
}
