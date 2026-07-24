using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface IRawEventRepository
{
    Task AddAsync(RawEvent rawEvent, CancellationToken cancellationToken = default);
    Task<RawEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RawEvent>> ListPendingAsync(int limit, CancellationToken cancellationToken = default);
    Task MarkProcessedAsync(
        Guid id,
        DateTimeOffset processedAtUtc,
        RawEventProcessingStatus status,
        string? processingError,
        CancellationToken cancellationToken = default);
}
