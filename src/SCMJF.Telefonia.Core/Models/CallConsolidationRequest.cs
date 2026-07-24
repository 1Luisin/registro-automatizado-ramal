using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallConsolidationRequest(
    Guid RecordId,
    Guid DeviceId,
    string CallId,
    int CorrelationOccurrence,
    IReadOnlyCollection<ParsedTelephonyEvent> Events,
    DateTimeOffset CreatedAtUtc)
{
    public Call? Baseline { get; init; }
}
