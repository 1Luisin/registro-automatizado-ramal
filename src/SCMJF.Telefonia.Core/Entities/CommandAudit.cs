using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Entities;

public sealed class CommandAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeviceId { get; set; }
    public Guid? CallId { get; set; }
    public YealinkCommandType CommandType { get; set; }
    public string CommandValue { get; set; } = string.Empty;
    public DateTimeOffset RequestedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public int? HttpStatusCode { get; set; }
    public string? Result { get; set; }
    public string? ErrorMessageSanitized { get; set; }
}
