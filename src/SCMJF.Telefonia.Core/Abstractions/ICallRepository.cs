using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ICallRepository
{
    Task<Call?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Call>> FindByCorrelationAsync(
        Guid deviceId,
        string callId,
        CancellationToken cancellationToken = default);
    Task AddAsync(Call callRecord, CancellationToken cancellationToken = default);
    Task UpdateAsync(Call callRecord, CancellationToken cancellationToken = default);
}
