namespace SCMJF.Telefonia.Listener;

public interface ITelephonyListenerControl
{
    bool IsRunning { get; }
    string? LastError { get; }
    Task StartListenerAsync(CancellationToken cancellationToken = default);
    Task StopListenerAsync(CancellationToken cancellationToken = default);
}
