namespace SCMJF.Telefonia.Core.Entities;

public sealed class HoldInterval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CallId { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? EndedAtUtc { get; set; }
    public long DurationSeconds { get; set; }
}
