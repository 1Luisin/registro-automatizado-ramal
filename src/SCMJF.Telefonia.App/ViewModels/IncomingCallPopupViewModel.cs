using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class IncomingCallPopupViewModel : ObservableObject, IDisposable
{
    private readonly ITelefoniaFacade _facade;
    private readonly Action _openApplication;
    private readonly Action _close;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(1));
    private readonly CancellationTokenSource _cancellation = new();
    private ActiveCallItem _call;
    private int _disposed;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _remoteExtension;
    [ObservableProperty] private string _localExtension;
    [ObservableProperty] private string _deviceName;
    [ObservableProperty] private string _status;
    [ObservableProperty] private string _elapsedText = "00:00:00";
    [ObservableProperty] private bool _canAnswer;
    [ObservableProperty] private bool _canReject;
    [ObservableProperty] private bool _canEnd;
    [ObservableProperty] private bool _canHold;
    [ObservableProperty] private bool _canResume;
    [ObservableProperty] private bool _canTransfer;
    [ObservableProperty] private bool _canCompact;
    [ObservableProperty] private bool _isCompact;
    [ObservableProperty] private bool _isTransferPanelOpen;
    [ObservableProperty] private string _transferDestination = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _commandMessage;
    [ObservableProperty] private string? _errorMessage;

    public IncomingCallPopupViewModel(
        ActiveCallItem call,
        ITelefoniaFacade facade,
        Action openApplication,
        Action close)
    {
        _call = call;
        _facade = facade;
        _openApplication = openApplication;
        _close = close;
        _name = call.Name;
        _remoteExtension = call.RemoteExtension;
        _localExtension = call.LocalExtension;
        _deviceName = call.DeviceName;
        _status = call.Status;
        _canAnswer = call.CanAnswer;
        _canReject = call.CanReject;
        _canEnd = call.CanEnd;
        _canHold = call.CanHold;
        _canResume = call.CanResume;
        _canTransfer = CanTransferCall(call);
        _canCompact = ShouldUseCompactLayout(call);
        _isCompact = _canCompact;
        _ = UpdateTimerAsync(_cancellation.Token);
    }

    public Guid CallId => _call.Id;
    public double PopupWidth => IsCompact ? 360d : 448d;

    [RelayCommand(CanExecute = nameof(CanAnswerCall))]
    private Task AnswerAsync() => SendAsync("ANSWER", "Atendendo...");

    [RelayCommand(CanExecute = nameof(CanRejectCall))]
    private Task RejectAsync() => SendAsync("REJECT", "Recusando...");

    [RelayCommand(CanExecute = nameof(CanEndCall))]
    private Task EndAsync() => SendAsync("END", "Encerrando...");

    [RelayCommand(CanExecute = nameof(CanHoldCall))]
    private Task HoldAsync() => SendAsync("HOLD", "Pausando chamada...");

    [RelayCommand(CanExecute = nameof(CanResumeCall))]
    private Task ResumeAsync() => SendAsync("UNHOLD", "Despausando chamada...");

    [RelayCommand(CanExecute = nameof(CanStartDirectTransfer))]
    private void StartDirectTransfer()
    {
        TransferDestination = string.Empty;
        ErrorMessage = null;
        CommandMessage = null;
        IsTransferPanelOpen = true;
        IsCompact = false;
    }

    [RelayCommand]
    private void CancelDirectTransfer()
    {
        IsTransferPanelOpen = false;
        TransferDestination = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanConfirmDirectTransfer))]
    private async Task ConfirmDirectTransferAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        CommandMessage = $"Transferindo para {TransferDestination}...";
        try
        {
            var result = await _facade.TransferDirectAsync(
                _call.DeviceId,
                _call.Id,
                TransferDestination);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
                CommandMessage = null;
                return;
            }

            CommandMessage = result.Message;
            IsTransferPanelOpen = false;
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            CommandMessage = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenApplication() => _openApplication();

    [RelayCommand]
    private void Close() => _close();

    [RelayCommand(CanExecute = nameof(CanCompactPopup))]
    private void Compact() => IsCompact = true;

    [RelayCommand]
    private void Expand() => IsCompact = false;

    public void Update(ActiveCallItem call)
    {
        var wasRinging = _call.CanAnswer || _call.CanReject;
        _call = call;
        Name = call.Name;
        RemoteExtension = call.RemoteExtension;
        LocalExtension = call.LocalExtension;
        DeviceName = call.DeviceName;
        Status = call.Status;
        CanAnswer = call.CanAnswer;
        CanReject = call.CanReject;
        CanEnd = call.CanEnd;
        CanHold = call.CanHold;
        CanResume = call.CanResume;
        CanTransfer = CanTransferCall(call);
        CanCompact = ShouldUseCompactLayout(call);
        if (!CanCompact)
        {
            IsCompact = false;
        }
        else if (wasRinging)
        {
            IsCompact = true;
        }

        if (!CanTransfer)
        {
            IsTransferPanelOpen = false;
            TransferDestination = string.Empty;
        }
    }

    private async Task SendAsync(string type, string pendingStatus)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        CommandMessage = pendingStatus;
        try
        {
            var result = await _facade.SendCommandAsync(_call.DeviceId, _call.Id, type);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
                CommandMessage = null;
            }
            else
            {
                CommandMessage = result.Message;
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            CommandMessage = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanAnswerCall() => CanAnswer && !IsBusy;
    private bool CanRejectCall() => CanReject && !IsBusy;
    private bool CanEndCall() => CanEnd && !IsBusy;
    private bool CanHoldCall() => CanHold && !IsBusy;
    private bool CanResumeCall() => CanResume && !IsBusy;
    private bool CanStartDirectTransfer() => CanTransfer && !IsBusy;
    private bool CanConfirmDirectTransfer() =>
        CanTransfer &&
        !IsBusy &&
        TransferDestination.Length is >= 1 and <= 32 &&
        TransferDestination.All(char.IsAsciiDigit);
    private bool CanCompactPopup() => CanCompact;

    private static bool CanTransferCall(ActiveCallItem call) => call.CanHold || call.CanResume;

    private static bool ShouldUseCompactLayout(ActiveCallItem call) =>
        !call.CanAnswer &&
        !call.CanReject &&
        (call.CanEnd || call.CanHold || call.CanResume);

    partial void OnCanAnswerChanged(bool value) => AnswerCommand.NotifyCanExecuteChanged();
    partial void OnCanRejectChanged(bool value) => RejectCommand.NotifyCanExecuteChanged();
    partial void OnCanEndChanged(bool value) => EndCommand.NotifyCanExecuteChanged();
    partial void OnCanHoldChanged(bool value) => HoldCommand.NotifyCanExecuteChanged();
    partial void OnCanResumeChanged(bool value) => ResumeCommand.NotifyCanExecuteChanged();
    partial void OnCanTransferChanged(bool value)
    {
        StartDirectTransferCommand.NotifyCanExecuteChanged();
        ConfirmDirectTransferCommand.NotifyCanExecuteChanged();
    }
    partial void OnCanCompactChanged(bool value) => CompactCommand.NotifyCanExecuteChanged();
    partial void OnIsCompactChanged(bool value) => OnPropertyChanged(nameof(PopupWidth));

    partial void OnTransferDestinationChanged(string value)
    {
        var normalized = new string(value.Where(char.IsAsciiDigit).Take(32).ToArray());
        if (!string.Equals(value, normalized, StringComparison.Ordinal))
        {
            TransferDestination = normalized;
            return;
        }

        ConfirmDirectTransferCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        AnswerCommand.NotifyCanExecuteChanged();
        RejectCommand.NotifyCanExecuteChanged();
        EndCommand.NotifyCanExecuteChanged();
        HoldCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        StartDirectTransferCommand.NotifyCanExecuteChanged();
        ConfirmDirectTransferCommand.NotifyCanExecuteChanged();
    }

    private async Task UpdateTimerAsync(CancellationToken cancellationToken)
    {
        try
        {
            UpdateElapsed();
            while (await _timer.WaitForNextTickAsync(cancellationToken))
            {
                UpdateElapsed();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void UpdateElapsed()
    {
        var elapsed = DateTime.Now - _call.StartedLocal;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        ElapsedText = DurationDisplay.Format(elapsed);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _cancellation.Cancel();
        _cancellation.Dispose();
        _timer.Dispose();
        GC.SuppressFinalize(this);
    }
}
