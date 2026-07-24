using Microsoft.Extensions.Options;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.Services;

public sealed class RuntimeTelephonyListenerOptionsMonitor(TelephonyListenerOptions initialValue)
    : IOptionsMonitor<TelephonyListenerOptions>
{
    private readonly object _sync = new();
    private TelephonyListenerOptions _current = Clone(initialValue);
    private event Action<TelephonyListenerOptions, string?>? Changed;

    public TelephonyListenerOptions CurrentValue
    {
        get
        {
            lock (_sync) return Clone(_current);
        }
    }

    public TelephonyListenerOptions Get(string? name) => CurrentValue;

    public IDisposable OnChange(Action<TelephonyListenerOptions, string?> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        Changed += listener;
        return new Subscription(this, listener);
    }

    public void Update(TelephonyListenerOptions value)
    {
        ArgumentNullException.ThrowIfNull(value);
        TelephonyListenerOptions snapshot;
        lock (_sync)
        {
            _current = Clone(value);
            snapshot = Clone(_current);
        }

        Changed?.Invoke(snapshot, Options.DefaultName);
    }

    private static TelephonyListenerOptions Clone(TelephonyListenerOptions value) => new()
    {
        BindAddress = value.BindAddress,
        Port = value.Port,
        EnforceSourceIpValidation = value.EnforceSourceIpValidation,
        AllowedSourceIps = [.. value.AllowedSourceIps],
        RequireToken = value.RequireToken,
        Token = value.Token
    };

    private sealed class Subscription(
        RuntimeTelephonyListenerOptionsMonitor owner,
        Action<TelephonyListenerOptions, string?> listener) : IDisposable
    {
        public void Dispose() => owner.Changed -= listener;
    }
}

public sealed class ListenerConfigurationCoordinator(
    RuntimeTelephonyListenerOptionsMonitor monitor,
    ISettingsStore settings,
    ISecretStore secrets,
    IDeviceRepository devices,
    ITelephonyListenerControl listener) : IDisposable
{
    private const string ListenerTokenKey = "listener/token";
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TelephonyListenerOptions Current => monitor.CurrentValue;

    public async Task RefreshAsync(bool restartListener, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var enabledDevices = await devices.ListEnabledAsync(cancellationToken);
            var allowedIps = enabledDevices
                .Select(device => device.AllowedSourceIp ?? device.IpAddress)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var currentSettings = settings.Current;
            var token = await secrets.GetAsync(ListenerTokenKey, cancellationToken);
            var next = new TelephonyListenerOptions
            {
                BindAddress = currentSettings.ListenAddress,
                Port = currentSettings.Port,
                EnforceSourceIpValidation = true,
                AllowedSourceIps = allowedIps,
                RequireToken = currentSettings.RequireToken,
                Token = token
            };

            if (restartListener) await listener.StopListenerAsync(cancellationToken);
            monitor.Update(next);
            if (restartListener) await listener.StartListenerAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
