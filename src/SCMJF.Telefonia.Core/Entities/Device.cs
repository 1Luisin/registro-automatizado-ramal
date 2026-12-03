using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Entities;

public sealed class Device
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string LocalExtension { get; set; } = string.Empty;
    public string? Model { get; set; }
    public string? Firmware { get; set; }
    public DateTimeOffset? LastSeenUtc { get; set; }
    public DeviceRegistrationStatus RegistrationStatus { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? AllowedSourceIp { get; set; }
    public string AnswerCommand { get; set; } = "ANSWER";
    public string RejectCommand { get; set; } = "CANCEL";
    public string EndCommand { get; set; } = "CALLEND";
    public string SpeakerCommand { get; set; } = "SPEAKER";
    public string OkCommand { get; set; } = "OK";
    public string HoldCommand { get; set; } = "F_HOLD";
    public string ResumeCommand { get; set; } = "F2";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
