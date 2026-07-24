namespace SCMJF.Telefonia.Core.Entities;

public sealed class Contact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Extension { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
