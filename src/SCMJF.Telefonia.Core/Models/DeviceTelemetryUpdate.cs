using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed record DeviceTelemetryUpdate(
    Guid DeviceId,
    DateTimeOffset LastSeenUtc,
    string? Model,
    string? Firmware,
    string? LocalExtension,
    DeviceRegistrationStatus RegistrationStatus,
    DateTimeOffset UpdatedAtUtc);
