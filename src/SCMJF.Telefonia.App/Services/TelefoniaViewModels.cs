using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Services;

public sealed record DashboardSnapshot(
    bool ListenerRunning,
    string ReceiverAddress,
    int OnlineDevices,
    int ActiveCalls,
    int IncomingToday,
    int OutgoingToday,
    int MissedToday,
    TimeSpan AverageAnswerTime,
    IReadOnlyList<CallListItem> RecentCalls);

public sealed record CallListItem(
    Guid Id,
    Guid DeviceId,
    string DeviceName,
    DateTime LocalDateTime,
    string Direction,
    string Name,
    string RemoteExtension,
    string LocalExtension,
    string Status,
    TimeSpan RingDuration,
    TimeSpan TalkDuration,
    TimeSpan TotalDuration,
    bool WasTransferred);

public sealed record CallSearchFilter(
    DateTime? From,
    DateTime? To,
    string? Name,
    string? Extension,
    string? Direction,
    string? Status,
    Guid? DeviceId,
    bool MissedOnly,
    bool TransferredOnly,
    int Page,
    int PageSize);

public sealed record CallSearchResult(IReadOnlyList<CallListItem> Items, int TotalCount);

public sealed record ActiveCallItem(
    Guid Id,
    Guid DeviceId,
    string DeviceName,
    string Direction,
    string Name,
    string RemoteExtension,
    string LocalExtension,
    string Status,
    DateTime StartedLocal,
    bool CanAnswer,
    bool CanReject,
    bool CanEnd,
    bool CanHold,
    bool CanResume,
    CallDirection DirectionKind);

public sealed record DeviceItem(
    Guid Id,
    string Name,
    string MacAddress,
    string IpAddress,
    string LocalExtension,
    string? Model,
    string? Firmware,
    string RegistrationStatus,
    DateTime? LastSeenLocal,
    bool IsOnline,
    bool IsEnabled,
    bool HasCredential,
    string AllowedSourceIp,
    string AnswerCommand,
    string RejectCommand,
    string EndCommand,
    string SpeakerCommand,
    string OkCommand,
    string HoldCommand,
    string ResumeCommand);

public sealed record DeviceEditModel(
    Guid? Id,
    string Name,
    string MacAddress,
    string IpAddress,
    string LocalExtension,
    string? Model,
    string? Firmware,
    string AllowedSourceIp,
    string AnswerCommand,
    string RejectCommand,
    string EndCommand,
    string SpeakerCommand,
    string OkCommand,
    string HoldCommand,
    string ResumeCommand,
    bool IsEnabled);

public sealed record ContactItem(
    Guid Id,
    string Extension,
    string Name,
    string? Department,
    string? Notes,
    bool IsActive);

public sealed record RawEventItem(
    Guid Id,
    DateTime ReceivedLocal,
    string EventType,
    string? CallId,
    string RemoteIp,
    string ProcessingStatus,
    string? Error);

public sealed record CommandAuditItem(
    Guid Id,
    DateTime RequestedLocal,
    DateTime? CompletedLocal,
    Guid DeviceId,
    string DeviceName,
    Guid? CallId,
    string CommandType,
    int? HttpStatusCode,
    string Result,
    string? Error);

public sealed record CommandResult(bool Succeeded, int? HttpStatusCode, string Message, TimeSpan Duration);

public sealed record CallDetailsModel(
    CallListItem Summary,
    string MacAddress,
    string PhoneIp,
    string? LocalUri,
    string? RemoteUri,
    DateTime? EstablishedLocal,
    DateTime? TerminatedLocal,
    TimeSpan ConnectedDuration,
    TimeSpan HoldDuration,
    IReadOnlyList<TimelineItem> Timeline,
    IReadOnlyList<TimelineItem> Commands);

public sealed record TimelineItem(DateTime LocalDateTime, string Type, string Description, string? RawData);

public static class AttendanceTypeOptions
{
    public const string VoiceOnly = "Somente atendimento por voz.";
    public const string Vnc = "VNC";
    public const string AnyDesk = "ANYDESK";

    public static IReadOnlyList<string> All { get; } = [VoiceOnly, Vnc, AnyDesk];
}

public sealed record PostCallContext(
    Guid CallId,
    string Name,
    string RemoteExtension,
    string LocalExtension,
    string DeviceName,
    string Direction,
    DateTime StartedLocal,
    DateTime EndedLocal);

public sealed record PostCallFormOptions(
    IReadOnlyList<string> Registrations,
    IReadOnlyList<string> Sectors,
    IReadOnlyList<PostCallLocalityOption> Localities,
    string? CatalogNotice = null)
{
    public bool HasCatalogNotice => !string.IsNullOrWhiteSpace(CatalogNotice);
}

public sealed record PostCallLocalityOption(
    int Code,
    string Description,
    int SectorCode)
{
    public string Label => $"{Code} - {Description}";
}

public sealed record PostCallRecordInput(
    Guid CallId,
    string Registration,
    string Sector,
    string AttendanceType,
    string? IpOrCode,
    string Report,
    string Locality,
    string PerformedService);
