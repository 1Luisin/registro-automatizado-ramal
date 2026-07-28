using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Views;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class HistoryViewModel(ITelefoniaFacade facade) : OperationPageViewModel
{
    private CancellationTokenSource? _searchCancellation;

    [ObservableProperty] private DateTime? _from = DateTime.Today.AddDays(-30);
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    [ObservableProperty] private string? _nameSearch;
    [ObservableProperty] private string? _extensionSearch;
    [ObservableProperty] private string? _selectedDirection;
    [ObservableProperty] private string? _selectedStatus;
    [ObservableProperty] private DeviceItem? _selectedDevice;
    [ObservableProperty] private bool _missedOnly;
    [ObservableProperty] private bool _transferredOnly;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private CallListItem? _selectedCall;

    public override string Title => "Histórico";
    public override TelephonyDataArea LiveRefreshAreas =>
        TelephonyDataArea.Calls | TelephonyDataArea.Devices | TelephonyDataArea.Contacts;
    public override TimeSpan? LiveRefreshInterval => TimeSpan.FromSeconds(10);
    public ObservableCollection<CallListItem> Calls { get; } = [];
    public ObservableCollection<DeviceItem> Devices { get; } = [];
    public IReadOnlyList<string> Directions { get; } = ["Todas", "Recebida", "Efetuada", "Desconhecida"];
    public IReadOnlyList<string> Statuses { get; } = ["Todas", "Finalizada", "Perdida", "Rejeitada", "Cancelada pelo chamador", "Cancelada localmente", "Destino ocupado", "Transferida", "Incompleta", "Erro"];
    public int PageSize => 100;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    public override async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await RunBusyAsync(async () =>
        {
            var selectedDeviceId = SelectedDevice?.Id;
            var devices = await facade.GetDevicesAsync(cancellationToken);
            ObservableCollectionSynchronizer.SynchronizeByKey(Devices, devices, device => device.Id);
            SelectedDevice = selectedDeviceId is { } deviceId
                ? Devices.FirstOrDefault(device => device.Id == deviceId)
                : null;

            _searchCancellation?.Cancel();
            _searchCancellation?.Dispose();
            _searchCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var result = await facade.SearchCallsAsync(CreateFilter(), _searchCancellation.Token);
            var selectedCallId = SelectedCall?.Id;
            ObservableCollectionSynchronizer.SynchronizeByKey(Calls, result.Items, call => call.Id);
            SelectedCall = selectedCallId is { } callId
                ? Calls.FirstOrDefault(call => call.Id == callId)
                : null;

            TotalCount = result.TotalCount;
            OnPropertyChanged(nameof(TotalPages));
            StatusMessage = $"{TotalCount} ligação(ões) encontrada(s).";
        });
    }

    [RelayCommand]
    private Task SearchAsync()
    {
        Page = 1;
        return RefreshAsync();
    }

    [RelayCommand]
    private Task ClearFiltersAsync()
    {
        From = DateTime.Today.AddDays(-30);
        To = DateTime.Today;
        NameSearch = null;
        ExtensionSearch = null;
        SelectedDirection = null;
        SelectedStatus = null;
        SelectedDevice = null;
        MissedOnly = false;
        TransferredOnly = false;
        Page = 1;
        return RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(CanMovePrevious))]
    private Task PreviousPageAsync()
    {
        Page--;
        return RefreshAsync();
    }

    private bool CanMovePrevious() => Page > 1;

    [RelayCommand(CanExecute = nameof(CanMoveNext))]
    private Task NextPageAsync()
    {
        Page++;
        return RefreshAsync();
    }

    private bool CanMoveNext() => Page < TotalPages;

    [RelayCommand]
    private async Task OpenDetailsAsync(CallListItem? call)
    {
        call ??= SelectedCall;
        if (call is null)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var details = await facade.GetCallDetailsAsync(call.Id);
            if (details is not null)
            {
                new CallDetailsWindow(details) { Owner = Application.Current.MainWindow }.ShowDialog();
            }
        });
    }

    [RelayCommand]
    private void CopyExtension(CallListItem? call)
    {
        call ??= SelectedCall;
        if (call is not null)
        {
            Clipboard.SetText(call.RemoteExtension);
            StatusMessage = "Ramal/número copiado.";
        }
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exportar histórico de ligações",
            Filter = "Arquivo CSV (*.csv)|*.csv",
            FileName = $"historico-ligacoes-{DateTime.Now:yyyyMMdd-HHmm}.csv",
            AddExtension = true
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var all = await facade.SearchCallsAsync(CreateFilter() with { Page = 1, PageSize = 100_000 });
            var builder = new StringBuilder();
            builder.AppendLine("Data e hora;Direção;Nome;Ramal/Número;Ramal local;Dispositivo;Situação;Tempo tocando;Tempo conversado;Duração total;Transferida");
            foreach (var item in all.Items)
            {
                builder.Append(Csv(item.LocalDateTime.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("pt-BR")))).Append(';')
                    .Append(Csv(item.Direction)).Append(';').Append(Csv(item.Name)).Append(';')
                    .Append(Csv(item.RemoteExtension)).Append(';').Append(Csv(item.LocalExtension)).Append(';')
                    .Append(Csv(item.DeviceName)).Append(';').Append(Csv(item.Status)).Append(';')
                    .Append(DurationDisplay.Format(item.RingDuration)).Append(';').Append(DurationDisplay.Format(item.TalkDuration)).Append(';')
                    .Append(DurationDisplay.Format(item.TotalDuration)).Append(';').AppendLine(item.WasTransferred ? "Sim" : "Não");
            }

            await File.WriteAllTextAsync(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
            StatusMessage = $"Arquivo exportado: {dialog.FileName}";
        });
    }

    partial void OnPageChanged(int value)
    {
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    partial void OnTotalCountChanged(int value)
    {
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private CallSearchFilter CreateFilter() => new(
        From,
        To?.Date.AddDays(1).AddTicks(-1),
        NameSearch,
        ExtensionSearch,
        SelectedDirection is "Todas" ? null : SelectedDirection,
        SelectedStatus is "Todas" ? null : SelectedStatus,
        SelectedDevice?.Id,
        MissedOnly,
        TransferredOnly,
        Page,
        PageSize);

    private static string Csv(string? value)
    {
        var safe = value ?? string.Empty;
        if (safe.Length > 0 && safe[0] is '=' or '+' or '-' or '@') safe = "'" + safe;
        return $"\"{safe.Replace("\"", "\"\"")}\"";
    }
}
