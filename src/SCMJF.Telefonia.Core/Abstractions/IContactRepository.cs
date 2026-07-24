using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface IContactRepository
{
    Task<Contact?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Contact?> GetActiveByExtensionAsync(string extension, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Contact>> SearchAsync(string? search, CancellationToken cancellationToken = default);
    Task AddAsync(Contact contact, CancellationToken cancellationToken = default);
    Task UpdateAsync(Contact contact, CancellationToken cancellationToken = default);
}
