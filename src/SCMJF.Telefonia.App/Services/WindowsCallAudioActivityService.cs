using Microsoft.Extensions.Logging;

namespace SCMJF.Telefonia.App.Services;

public static class CallAudioDuckingPolicy
{
    public const float ReductionFactor = 0.5f;

    public static float CalculateReducedVolume(float originalVolume) =>
        Math.Clamp(originalVolume * ReductionFactor, 0f, 1f);
}

public sealed class CallAudioActivityState
{
    private readonly HashSet<Guid> _activeCalls = [];
    private readonly Lock _sync = new();

    public bool HasActiveCalls
    {
        get
        {
            lock (_sync)
            {
                return _activeCalls.Count > 0;
            }
        }
    }

    public bool Track(Guid callId)
    {
        lock (_sync)
        {
            return _activeCalls.Add(callId);
        }
    }

    public bool End(Guid callId)
    {
        lock (_sync)
        {
            return _activeCalls.Remove(callId);
        }
    }

    public bool Reconcile(IEnumerable<Guid> activeCallIds)
    {
        lock (_sync)
        {
            var current = activeCallIds.ToHashSet();
            if (_activeCalls.SetEquals(current))
            {
                return false;
            }

            _activeCalls.Clear();
            _activeCalls.UnionWith(current);
            return true;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _activeCalls.Clear();
        }
    }
}

public interface ICallAudioDuckingController
{
    bool IsActive { get; }
    void SetActive(bool active);
}

public sealed class WindowsCallAudioActivityService : IDisposable
{
    private readonly ITelefoniaFacade _facade;
    private readonly ICallAudioDuckingController _controller;
    private readonly ILogger<WindowsCallAudioActivityService> _logger;
    private readonly CallAudioActivityState _state = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Task _reconciliationTask;
    private int _disposed;

    public WindowsCallAudioActivityService(
        ITelefoniaFacade facade,
        ICallAudioDuckingController controller,
        ILogger<WindowsCallAudioActivityService> logger)
    {
        _facade = facade;
        _controller = controller;
        _logger = logger;
        facade.IncomingCall += OnCallChanged;
        facade.ActiveCallChanged += OnCallChanged;
        facade.CallEnded += OnCallEnded;
        _reconciliationTask = ReconcileAsync(_cancellation.Token);
    }

    private void OnCallChanged(object? sender, ActiveCallItem call)
    {
        if (Volatile.Read(ref _disposed) == 0 && _state.Track(call.Id))
        {
            ApplyState();
        }
    }

    private void OnCallEnded(object? sender, Guid callId)
    {
        if (Volatile.Read(ref _disposed) == 0 && _state.End(callId))
        {
            ApplyState();
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var calls = await _facade.GetActiveCallsAsync(cancellationToken).ConfigureAwait(false);
                    if (_state.Reconcile(calls.Select(call => call.Id)))
                    {
                        ApplyState();
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        "Não foi possível reconciliar a sessão de áudio de chamada: {ExceptionType}",
                        exception.GetType().Name);
                }

                if (!await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void ApplyState()
    {
        try
        {
            _controller.SetActive(_state.HasActiveCalls);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Não foi possível atualizar a redução de áudio da chamada: {ExceptionType}",
                exception.GetType().Name);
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
        _cancellation.Cancel();
        try
        {
            _reconciliationTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
        }

        _state.Clear();
        _controller.SetActive(false);
        _cancellation.Dispose();
    }
}
