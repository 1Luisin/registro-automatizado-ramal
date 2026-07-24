using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Entities;

public sealed class RawEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? DeviceId { get; set; }
    public TelephonyEventType EventType { get; set; }
    public string RawEventName { get; set; } = string.Empty;
    public string? CallId { get; set; }
    public string? RemoteIp { get; set; }
    public string QueryString { get; set; } = string.Empty;
    public string ParametersJson { get; set; } = "{}";
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public RawEventProcessingStatus ProcessingStatus { get; set; } = RawEventProcessingStatus.Pending;
    public string? ProcessingError { get; set; }
}
