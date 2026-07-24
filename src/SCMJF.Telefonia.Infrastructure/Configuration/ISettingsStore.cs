namespace SCMJF.Telefonia.Infrastructure.Configuration;

public interface ISettingsStore
{
    TelefoniaSettings Current { get; }
    Task<TelefoniaSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(TelefoniaSettings settings, CancellationToken cancellationToken = default);
}
