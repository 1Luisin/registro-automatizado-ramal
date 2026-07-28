using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class DashboardViewModel(
    ITelefoniaFacade facade,
    IHttpClientFactory httpClientFactory,
    ISettingsStore settingsStore) : OperationPageViewModel
{
    [ObservableProperty] private bool _listenerRunning;
    [ObservableProperty] private string _receiverAddress = string.Empty;
    [ObservableProperty] private int _onlineDevices;
    [ObservableProperty] private int _activeCalls;
    [ObservableProperty] private int _incomingToday;
    [ObservableProperty] private int _outgoingToday;
    [ObservableProperty] private int _missedToday;
    [ObservableProperty] private string _averageAnswerTime = "00:00:00";

    public override string Title => "Dashboard";
    public override TelephonyDataArea LiveRefreshAreas =>
        TelephonyDataArea.Calls | TelephonyDataArea.Devices | TelephonyDataArea.Contacts;
    public override TimeSpan? LiveRefreshInterval => TimeSpan.FromSeconds(5);
    public ObservableCollection<CallListItem> RecentCalls { get; } = [];

    public override Task RefreshAsync(CancellationToken cancellationToken = default) => RunBusyAsync(async () =>
    {
        var snapshot = await facade.GetDashboardAsync(cancellationToken);
        ListenerRunning = snapshot.ListenerRunning;
        ReceiverAddress = snapshot.ReceiverAddress;
        OnlineDevices = snapshot.OnlineDevices;
        ActiveCalls = snapshot.ActiveCalls;
        IncomingToday = snapshot.IncomingToday;
        OutgoingToday = snapshot.OutgoingToday;
        MissedToday = snapshot.MissedToday;
        AverageAnswerTime = DurationDisplay.Format(snapshot.AverageAnswerTime);
        ObservableCollectionSynchronizer.SynchronizeByKey(RecentCalls, snapshot.RecentCalls, call => call.Id);
    });

    [RelayCommand]
    private Task TestReceiverAsync() => RunBusyAsync(async () =>
    {
        var settings = settingsStore.Current;
        using var response = await httpClientFactory.CreateClient("ListenerHealth")
            .GetAsync($"http://127.0.0.1:{settings.Port}/health");
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<HealthResponse>();
        StatusMessage = result?.Status == "ok" ? "Receptor respondeu corretamente." : "Resposta inesperada do receptor.";
    });

    [RelayCommand]
    private void CopyReceiverAddress()
    {
        Clipboard.SetText(settingsStore.Current.GetPublicBaseUri().ToString());
        StatusMessage = "Endereço copiado para a área de transferência.";
    }

    private sealed record HealthResponse(string Status);
}
