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
    public string Service { get; set; } = string.Empty;
    public string PerformedService { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
