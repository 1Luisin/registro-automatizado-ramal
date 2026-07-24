using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed class ParsedTelephonyEvent
{
    private static readonly IReadOnlyDictionary<string, string?> EmptyParameters =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    public TelephonyEventType EventType { get; init; }
    public string RawEventName { get; init; } = string.Empty;
    public DateTimeOffset ReceivedAtUtc { get; init; }
    public string? RemoteIp { get; init; }
    public string? QueryString { get; init; }
    public string? MacAddress { get; init; }
    public string? PhoneIp { get; init; }
    public string? Model { get; init; }
    public string? Firmware { get; init; }
    public string? LocalExtension { get; init; }
    public string? RemoteExtension { get; init; }
    public string? LocalUri { get; init; }
    public string? RemoteUri { get; init; }
    public string? DisplayedRemoteName { get; init; }
    public string? CallId { get; init; }
    public string? CallerId { get; init; }
    public string? CalledNumber { get; init; }
    public string? Token { get; init; }
    public IReadOnlyDictionary<string, string?> Parameters { get; init; } = EmptyParameters;
    public IReadOnlyDictionary<string, string?> UnknownParameters { get; init; } = EmptyParameters;

    public string? EffectivePhoneIp => PhoneIp ?? RemoteIp;

    public bool IsCallEvent => EventType is >= TelephonyEventType.Incoming and <= TelephonyEventType.AnswerNewIncoming;

    public bool IsDeviceEvent => EventType is >= TelephonyEventType.PhoneStarted and <= TelephonyEventType.AutopFinished;
}
