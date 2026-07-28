using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Views;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.ViewModels;

public sealed partial class ActiveCallsViewModel : OperationPageViewModel, IDisposable
{
    private readonly ITelefoniaFacade _facade;
    private int _disposed;

    public ActiveCallsViewModel(ITelefoniaFacade facade)
    {
        _facade = facade;
        facade.IncomingCall += OnCallChanged;
        facade.ActiveCallChanged += OnCallChanged;
        facade.CallEnded += OnCallEnded;
    }

    public override string Title => "Ligações ativas";
    public override TelephonyDataArea LiveRefreshAreas =>
        TelephonyDataArea.Calls | TelephonyDataArea.Devices | TelephonyDataArea.Contacts;
    public override TimeSpan? LiveRefreshInterval => TimeSpan.FromSeconds(2);
    public ObservableCollection<ActiveCallItem> Calls { get; } = [];

    public override Task RefreshAsync(CancellationToken cancellationToken = default) => RunBusyAsync(async () =>
    {
        var calls = await _facade.GetActiveCallsAsync(cancellationToken);
        ObservableCollectionSynchronizer.SynchronizeByKey(Calls, calls, call => call.Id);
    });

    [RelayCommand]
    private Task AnswerAsync(ActiveCallItem? call) => ExecuteAsync(call, "ANSWER", "Atendendo...");

    [RelayCommand]
    private Task RejectAsync(ActiveCallItem? call) => ExecuteAsync(call, "REJECT", "Recusando...");

    [RelayCommand]
    private Task EndAsync(ActiveCallItem? call) => ExecuteAsync(call, "END", "Encerrando...");

    [RelayCommand]
    private async Task OpenDetailsAsync(ActiveCallItem? call)
    {
        if (call is null)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var details = await _facade.GetCallDetailsAsync(call.Id);
            if (details is not null)
            {
                new CallDetailsWindow(details) { Owner = Application.Current.MainWindow }.ShowDialog();
            }
        });
    }

    [RelayCommand]
    private void CopyExtension(ActiveCallItem? call)
    {
        if (call is not null)
        {
            Clipboard.SetText(call.RemoteExtension);
            StatusMessage = "Ramal/número copiado.";
        }
    }

    private Task ExecuteAsync(ActiveCallItem? call, string command, string pendingMessage)
    {
        if (call is null)
        {
            return Task.CompletedTask;
        }

        return RunBusyAsync(async () =>
        {
            StatusMessage = pendingMessage;
            var result = await _facade.SendCommandAsync(call.DeviceId, call.Id, command);
            StatusMessage = result.Message;
            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
            }
        });
    }

    private void OnCallChanged(object? sender, ActiveCallItem call)
        => DispatchToUi(() =>
        {
            var existing = Calls.FirstOrDefault(item => item.Id == call.Id);
            if (existing is not null)
            {
                Calls[Calls.IndexOf(existing)] = call;
            }
            else
            {
                Calls.Insert(0, call);
            }
        });

    private void OnCallEnded(object? sender, Guid callId)
        => DispatchToUi(() =>
        {
            var existing = Calls.FirstOrDefault(item => item.Id == callId);
            if (existing is not null)
            {
                Calls.Remove(existing);
            }
        });

    private void DispatchToUi(Action action)
    {
        if (Volatile.Read(ref _disposed) != 0 ||
            Application.Current?.Dispatcher is not { } dispatcher ||
            dispatcher.HasShutdownStarted ||
            dispatcher.HasShutdownFinished)
        {
            return;
        }

        try
        {
            _ = dispatcher.BeginInvoke(new Action(() =>
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    action();
                }
            }));
        }
        catch (InvalidOperationException) when (
            dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _facade.IncomingCall -= OnCallChanged;
        _facade.ActiveCallChanged -= OnCallChanged;
        _facade.CallEnded -= OnCallEnded;
    }
}
