using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ICommandAuditRepository
{
    Task AddAsync(CommandAudit audit, CancellationToken cancellationToken = default);
    Task UpdateAsync(CommandAudit audit, CancellationToken cancellationToken = default);
}
