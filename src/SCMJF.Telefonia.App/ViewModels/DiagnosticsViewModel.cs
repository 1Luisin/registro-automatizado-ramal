using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Maintenance;
using SCMJF.Telefonia.Infrastructure.Security;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class DiagnosticsViewModel(
    ITelefoniaFacade facade,
    ApplicationPaths paths,
    ISettingsStore settings,
    IDatabaseMaintenanceService maintenance,
    IDiagnosticPackageService diagnosticPackage,
    ITelephonyListenerControl listener) : OperationPageViewModel
{
    [ObservableProperty] private bool _unknownOnly;
    [ObservableProperty] private string _listenerStatus = "Verificando...";
    [ObservableProperty] private string _integrityStatus = "Não verificada";

    public override string Title => "Diagnóstico";
    public override TelephonyDataArea LiveRefreshAreas =>
        TelephonyDataArea.RawEvents | TelephonyDataArea.CommandAudits | TelephonyDataArea.Devices;
    public override TimeSpan? LiveRefreshInterval => TimeSpan.FromSeconds(2);
    public string DatabasePath => paths.DatabasePath;
    public string LogPath => paths.LogDirectory;
    public string LocalIpAddresses => string.Join(", ", GetLocalAddresses());
    public ObservableCollection<RawEventItem> RawEvents { get; } = [];
    public ObservableCollection<CommandAuditItem> CommandAudits { get; } = [];
    public IReadOnlyList<string> SimulationEvents { get; } = ["INCOMING", "ESTABLISHED", "HOLD", "UNHOLD", "TERMINATED", "MISSED", "REJECTED"];

    public override Task RefreshAsync(CancellationToken cancellationToken = default)
        => RunBusyAsync(() => LoadAsync(cancellationToken));

    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var lastError = SensitiveDataSanitizer.Sanitize(listener.LastError);
        ListenerStatus = listener.IsRunning
            ? $"Ativo em {settings.Current.ListenAddress}:{settings.Current.Port}"
            : string.IsNullOrWhiteSpace(lastError)
                ? "Parado ou porta ocupada"
                : $"Parado: {lastError}";
        var eventsTask = facade.GetRecentRawEventsAsync(UnknownOnly, cancellationToken);
        var auditsTask = facade.GetRecentCommandAuditsAsync(cancellationToken);
        await Task.WhenAll(eventsTask, auditsTask);
        var events = await eventsTask;
        ObservableCollectionSynchronizer.SynchronizeByKey(RawEvents, events, item => item.Id);

        ObservableCollectionSynchronizer.SynchronizeByKey(
            CommandAudits,
            await auditsTask,
            item => item.Id);
    }

    [RelayCommand]
    private Task SimulateAsync(string? eventName) => RunBusyAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(eventName))
        {
            return;
        }

        await facade.SimulateAsync(eventName);
        StatusMessage = $"Evento {eventName} enviado ao pipeline real.";
        await LoadAsync();
    });

    [RelayCommand]
    private Task CheckIntegrityAsync() => RunBusyAsync(async () =>
    {
        var result = await maintenance.CheckIntegrityAsync();
        IntegrityStatus = result.Message;
        if (!result.IsValid)
        {
            ErrorMessage = result.Message;
        }
    });

    [RelayCommand]
    private Task GeneratePackageAsync() => RunBusyAsync(async () =>
    {
        var package = await diagnosticPackage.CreateAsync();
        StatusMessage = $"Pacote sem credenciais gerado em {package}";
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{package}\"") { UseShellExecute = true });
    });

    [RelayCommand]
    private void OpenDatabaseFolder()
        => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{paths.DataDirectory}\"") { UseShellExecute = true });

    [RelayCommand]
    private void OpenLogFolder()
        => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{paths.LogDirectory}\"") { UseShellExecute = true });

    partial void OnUnknownOnlyChanged(bool value) => _ = RefreshAsync();

    private static IEnumerable<string> GetLocalAddresses()
    {
        try
        {
            return Dns.GetHostAddresses(Dns.GetHostName())
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                .Select(address => address.ToString())
                .Distinct()
                .OrderBy(value => value)
                .ToArray();
        }
        catch (SocketException)
        {
            return ["Indisponível"];
        }
    }
}
