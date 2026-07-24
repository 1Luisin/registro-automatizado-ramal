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
    [ObservableProperty] private bool _isBusy;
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
        _ = UpdateTimerAsync(_cancellation.Token);
    }

    public Guid CallId => _call.Id;

    [RelayCommand]
    private Task AnswerAsync() => SendAsync("ANSWER", "Atendendo...");

    [RelayCommand]
    private Task RejectAsync() => SendAsync("REJECT", "Recusando...");

    [RelayCommand]
    private Task EndAsync() => SendAsync("END", "Encerrando...");

    [RelayCommand]
    private void OpenApplication() => _openApplication();

    [RelayCommand]
    private void Close() => _close();

    public void Update(ActiveCallItem call)
    {
        _call = call;
        Name = call.Name;
        RemoteExtension = call.RemoteExtension;
        LocalExtension = call.LocalExtension;
        DeviceName = call.DeviceName;
        Status = call.Status;
        CanAnswer = call.CanAnswer;
        CanReject = call.CanReject;
        CanEnd = call.CanEnd;
        ErrorMessage = null;
    }

    private async Task SendAsync(string type, string pendingStatus)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        Status = pendingStatus;
        try
        {
            var result = await _facade.SendCommandAsync(_call.DeviceId, _call.Id, type);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
                Status = _call.Status;
            }
            else
            {
                Status = result.Message;
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            Status = _call.Status;
        }
        finally
        {
            IsBusy = false;
        }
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
