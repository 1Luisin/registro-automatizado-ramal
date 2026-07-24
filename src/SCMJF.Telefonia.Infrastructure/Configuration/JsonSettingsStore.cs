using System.Text.Json;

namespace SCMJF.Telefonia.Infrastructure.Configuration;

public sealed class JsonSettingsStore(ApplicationPaths paths) : ISettingsStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private TelefoniaSettings _current = new();

    public TelefoniaSettings Current => _current;

    public async Task<TelefoniaSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            paths.EnsureCreated();
            if (!File.Exists(paths.SettingsPath))
            {
                await SaveCoreAsync(_current, cancellationToken).ConfigureAwait(false);
                return _current;
            }

            await using var stream = File.OpenRead(paths.SettingsPath);
            var loaded = await JsonSerializer.DeserializeAsync<TelefoniaSettings>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false) ?? new TelefoniaSettings();
            loaded.Validate();
            _current = loaded;
            return loaded;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(TelefoniaSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(settings, cancellationToken).ConfigureAwait(false);
            _current = settings;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveCoreAsync(TelefoniaSettings settings, CancellationToken cancellationToken)
    {
        paths.EnsureCreated();
        var temporaryPath = paths.SettingsPath + ".tmp";
        await using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporaryPath, paths.SettingsPath, true);
    }

    public void Dispose() => _gate.Dispose();
}
