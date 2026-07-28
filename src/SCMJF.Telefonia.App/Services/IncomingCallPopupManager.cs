using System.Media;
using System.Windows;
using System.Windows.Threading;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.App.Views;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.App.Services;

public sealed class IncomingCallPopupManager : IDisposable
{
    private readonly ITelefoniaFacade _facade;
    private readonly ISettingsStore _settings;
    private readonly MainWindow _mainWindow;
    private readonly Dictionary<Guid, PopupEntry> _popups = [];
    private readonly HashSet<Guid> _connectedPopupShown = [];
    private int _disposed;

    public IncomingCallPopupManager(ITelefoniaFacade facade, ISettingsStore settings, MainWindow mainWindow)
    {
        _facade = facade;
        _settings = settings;
        _mainWindow = mainWindow;
        facade.IncomingCall += OnIncomingCall;
        facade.ActiveCallChanged += OnActiveCallChanged;
        facade.CallEnded += OnCallEnded;
    }

    private void OnIncomingCall(object? sender, ActiveCallItem call)
    {
        if (Volatile.Read(ref _disposed) != 0 || _settings.Current.NotificationsPaused)
        {
            return;
        }

        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            ShowOrUpdate(call);
            if (IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call) && _popups.ContainsKey(call.Id))
            {
                _connectedPopupShown.Add(call.Id);
            }
        });
    }

    private void OnActiveCallChanged(object? sender, ActiveCallItem call)
        => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_popups.TryGetValue(call.Id, out var popup))
            {
                popup.ViewModel.Update(call);
                if (IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call))
                {
                    _connectedPopupShown.Add(call.Id);
                    popup.Window.Activate();
                }

                return;
            }

            if (!_settings.Current.NotificationsPaused &&
                IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call) &&
                !_connectedPopupShown.Contains(call.Id))
            {
                ShowOrUpdate(call);
                if (_popups.ContainsKey(call.Id))
                {
                    _connectedPopupShown.Add(call.Id);
                }
            }
        });

    private void OnCallEnded(object? sender, Guid callId)
        => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            _connectedPopupShown.Remove(callId);
            ClosePopup(callId);
        });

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
        if (_settings.Current.PopupSoundEnabled)
        {
            SystemSounds.Asterisk.Play();
        }

        var durationSeconds = _settings.Current.PopupDurationSeconds;
        if (durationSeconds > 0)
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

        _facade.IncomingCall -= OnIncomingCall;
        _facade.ActiveCallChanged -= OnActiveCallChanged;
        _facade.CallEnded -= OnCallEnded;
        foreach (var entry in _popups.Values.ToArray())
        {
            entry.Window.Close();
        }
        _popups.Clear();
        _connectedPopupShown.Clear();
    }

    private sealed record PopupEntry(
        IncomingCallPopupWindow Window,
        IncomingCallPopupViewModel ViewModel,
        CancellationTokenSource AutoCloseCancellation);
}
