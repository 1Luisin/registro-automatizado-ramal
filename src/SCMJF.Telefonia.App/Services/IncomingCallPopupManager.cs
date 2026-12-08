using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.App.Views;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.App.Services;

public sealed class IncomingCallPopupManager : IDisposable
{
    private static readonly TimeSpan CommandChannelMaintenanceInterval = TimeSpan.FromSeconds(10);
    private readonly ITelefoniaFacade _facade;
    private readonly IYealinkCommandService _commands;
    private readonly ISettingsStore _settings;
    private readonly IIncomingCallSoundPlayer _soundPlayer;
    private readonly MainWindow _mainWindow;
    private readonly ILogger<IncomingCallPopupManager> _logger;
    private readonly Dictionary<Guid, PopupEntry> _popups = [];
    private readonly Dictionary<Guid, PopupStage> _highestStageShown = [];
    private readonly Dictionary<Guid, int> _missingSnapshotCounts = [];
    private readonly HashSet<Guid> _terminalCalls = [];
    private readonly CancellationTokenSource _reconciliationCancellation = new();
    private readonly Task _reconciliationTask;
    private readonly Task _commandChannelMaintenanceTask;
    private int _disposed;

    public IncomingCallPopupManager(
        ITelefoniaFacade facade,
        IYealinkCommandService commands,
        ISettingsStore settings,
        IIncomingCallSoundPlayer soundPlayer,
        MainWindow mainWindow,
        ILogger<IncomingCallPopupManager> logger)
    {
        _facade = facade;
        _commands = commands;
        _settings = settings;
        _soundPlayer = soundPlayer;
        _mainWindow = mainWindow;
        _logger = logger;
        facade.IncomingCall += OnIncomingCall;
        facade.ActiveCallChanged += OnActiveCallChanged;
        facade.CallEnded += OnCallEnded;
        _reconciliationTask = ReconcileActiveCallsAsync(_reconciliationCancellation.Token);
        _commandChannelMaintenanceTask = MaintainCommandChannelsAsync(_reconciliationCancellation.Token);
    }

    private void OnIncomingCall(object? sender, ActiveCallItem call)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        DispatchToUi(() => ApplyCall(call, activateWhenStageChanges: true));
    }

    private void OnActiveCallChanged(object? sender, ActiveCallItem call)
        => DispatchToUi(() => ApplyCall(call, activateWhenStageChanges: true));

    private void OnCallEnded(object? sender, Guid callId)
        => DispatchToUi(() =>
        {
            _terminalCalls.Add(callId);
            _missingSnapshotCounts.Remove(callId);
            _highestStageShown.Remove(callId);
            ClosePopup(callId);
        });

    private void ApplyCall(ActiveCallItem call, bool activateWhenStageChanges)
    {
        if (_terminalCalls.Contains(call.Id))
        {
            return;
        }

        var stage = GetPopupStage(call);
        if (_popups.TryGetValue(call.Id, out var popup))
        {
            popup.ViewModel.Update(call);
            if (stage == PopupStage.Controllable)
            {
                popup.AutoCloseCancellation.Cancel();
                _soundPlayer.StopPlayback(call.Id);
            }

            var previousStage = _highestStageShown.GetValueOrDefault(call.Id);
            if (stage > previousStage)
            {
                _highestStageShown[call.Id] = stage;
                if (activateWhenStageChanges)
                {
                    popup.Window.Activate();
                }
            }

            return;
        }

        if (_settings.Current.NotificationsPaused ||
            stage == PopupStage.None ||
            (_highestStageShown.TryGetValue(call.Id, out var shownStage) && shownStage >= stage))
        {
            return;
        }

        ShowOrUpdate(call);
        if (_popups.ContainsKey(call.Id))
        {
            _highestStageShown[call.Id] = stage;
            _logger.LogDebug(
                "Pop-up aberto para a chamada {CallId} no estágio {PopupStage}",
                call.Id,
                stage);
        }
    }

    private static PopupStage GetPopupStage(ActiveCallItem call)
    {
        if (call.CanAnswer || call.CanReject)
        {
            return PopupStage.Ringing;
        }

        return IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call)
            ? PopupStage.Controllable
            : PopupStage.None;
    }

    private async Task MaintainCommandChannelsAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(CommandChannelMaintenanceInterval);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var devices = await _facade.GetDevicesAsync(cancellationToken).ConfigureAwait(false);
                var warmUps = devices
                    .Where(device => device.IsEnabled && device.HasCredential)
                    .Select(device => WarmUpDeviceSafelyAsync(device.Id, cancellationToken));
                await Task.WhenAll(warmUps).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(
                    "Não foi possível manter os canais de comando preparados: {ExceptionType}",
                    exception.GetType().Name);
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task WarmUpDeviceSafelyAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        try
        {
            await _commands.WarmUpAsync(deviceId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                "Canal de comando do telefone {DeviceId} ainda não está pronto: {ExceptionType}",
                deviceId,
                exception.GetType().Name);
        }
    }

    private async Task ReconcileActiveCallsAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    var calls = await _facade.GetActiveCallsAsync(cancellationToken).ConfigureAwait(false);
                    await DispatchToUiAsync(
                            () => ReconcileActiveCalls(calls),
                            cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        exception,
                        "Não foi possível reconciliar os pop-ups com as chamadas ativas");
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void ReconcileActiveCalls(IReadOnlyList<ActiveCallItem> calls)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var activeIds = calls.Select(call => call.Id).ToHashSet();
        foreach (var call in calls)
        {
            _missingSnapshotCounts.Remove(call.Id);
            ApplyCall(call, activateWhenStageChanges: false);
        }

        var trackedCallIds = _popups.Keys
            .Concat(_highestStageShown.Keys)
            .Distinct()
            .Where(callId => !activeIds.Contains(callId))
            .ToArray();
        foreach (var callId in trackedCallIds)
        {
            var missingCount = _missingSnapshotCounts.GetValueOrDefault(callId) + 1;
            if (missingCount < 2)
            {
                _missingSnapshotCounts[callId] = missingCount;
                continue;
            }

            _missingSnapshotCounts.Remove(callId);
            _highestStageShown.Remove(callId);
            ClosePopup(callId);
        }
    }

    private async Task DispatchToUiAsync(Action action, CancellationToken cancellationToken)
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
            await dispatcher.InvokeAsync(
                    action,
                    DispatcherPriority.Background,
                    cancellationToken)
                .Task
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (InvalidOperationException) when (
            dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
        }
    }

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
            _ = dispatcher.BeginInvoke(action, DispatcherPriority.Background);
        }
        catch (InvalidOperationException) when (
            dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
        }
    }

    private void ShowOrUpdate(ActiveCallItem call)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (_popups.TryGetValue(call.Id, out var existing))
        {
            existing.ViewModel.Update(call);
            existing.Window.Activate();
            return;
        }

        IncomingCallPopupWindow? window = null;
        var viewModel = new IncomingCallPopupViewModel(call, _facade, OpenApplication, () => ClosePopup(call.Id));
        window = new IncomingCallPopupWindow { DataContext = viewModel };
        var autoCloseCancellation = new CancellationTokenSource();
        var entry = new PopupEntry(window, viewModel, autoCloseCancellation);
        _popups.Add(call.Id, entry);
        window.Closed += (_, _) =>
        {
            _soundPlayer.StopPlayback(call.Id);
            if (_popups.Remove(call.Id, out var removed))
            {
                removed.AutoCloseCancellation.Cancel();
                removed.AutoCloseCancellation.Dispose();
                removed.ViewModel.Dispose();
                PositionPopups();
            }
        };
        window.Show();
        window.UpdateLayout();
        PositionPopups();
        if (_settings.Current.PopupSoundEnabled && GetPopupStage(call) == PopupStage.Ringing)
        {
            _soundPlayer.Play(call.Id, _settings.Current.PopupSoundPath);
        }

        var durationSeconds = _settings.Current.PopupDurationSeconds;
        if (durationSeconds > 0 && GetPopupStage(call) == PopupStage.Ringing)
        {
            _ = CloseAfterDelayAsync(
                call.Id,
                window.Dispatcher,
                durationSeconds,
                autoCloseCancellation.Token);
        }
    }

    private async Task CloseAfterDelayAsync(
        Guid callId,
        Dispatcher dispatcher,
        int durationSeconds,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(durationSeconds), cancellationToken).ConfigureAwait(false);
            await dispatcher.InvokeAsync(
                    () => ClosePopup(callId),
                    DispatcherPriority.Normal,
                    cancellationToken)
                .Task
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (InvalidOperationException) when (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
        }
    }

    private void OpenApplication()
    {
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.ScheduleEnsureVisibleOnCurrentMonitor();
        _mainWindow.Activate();
    }

    private void ClosePopup(Guid callId)
    {
        if (_popups.TryGetValue(callId, out var entry))
        {
            entry.Window.Close();
        }
    }

    private void PositionPopups()
    {
        var workArea = SystemParameters.WorkArea;
        var offset = 16d;
        foreach (var entry in _popups.Values.OrderBy(value => value.ViewModel.CallId))
        {
            entry.Window.Left = workArea.Right - entry.Window.ActualWidth - 16;
            entry.Window.Top = workArea.Bottom - entry.Window.ActualHeight - offset;
            offset += entry.Window.ActualHeight + 10;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _reconciliationCancellation.Cancel();
        try
        {
            _reconciliationTask.GetAwaiter().GetResult();
            _commandChannelMaintenanceTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (_reconciliationCancellation.IsCancellationRequested)
        {
        }
        _facade.IncomingCall -= OnIncomingCall;
        _facade.ActiveCallChanged -= OnActiveCallChanged;
        _facade.CallEnded -= OnCallEnded;
        foreach (var entry in _popups.Values.ToArray())
        {
            entry.Window.Close();
        }
        _popups.Clear();
        _highestStageShown.Clear();
        _missingSnapshotCounts.Clear();
        _terminalCalls.Clear();
        _reconciliationCancellation.Dispose();
    }

    private enum PopupStage
    {
        None,
        Ringing,
        Controllable
    }

    private sealed record PopupEntry(
        IncomingCallPopupWindow Window,
        IncomingCallPopupViewModel ViewModel,
        CancellationTokenSource AutoCloseCancellation);
}
