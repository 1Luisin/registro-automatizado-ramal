namespace SCMJF.Telefonia.Infrastructure.Yealink;

internal sealed class YealinkCommandChannel(
    string userName,
    string password,
    HttpClient client,
    TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _warmUpGate = new(1, 1);
    private CancellationTokenSource? _activeWarmUp;
    private long _lastActivityUtcTicks;

    public HttpClient Client { get; } = client;

    public bool Matches(string candidateUserName, string candidatePassword) =>
        string.Equals(userName, candidateUserName, StringComparison.Ordinal) &&
        string.Equals(password, candidatePassword, StringComparison.Ordinal);

    public async Task WarmUpAsync(
        Uri uri,
        TimeSpan timeout,
        TimeSpan freshness,
        CancellationToken cancellationToken)
    {
        if (IsFresh(freshness))
        {
            return;
        }

        await _warmUpGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsFresh(freshness))
            {
                return;
            }

            using var timeoutCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCancellation.CancelAfter(timeout);
            Interlocked.Exchange(ref _activeWarmUp, timeoutCancellation)?.Dispose();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                using var response = await Client.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeoutCancellation.Token)
                    .ConfigureAwait(false);
                MarkActivity();
            }
            finally
            {
                Interlocked.CompareExchange(ref _activeWarmUp, null, timeoutCancellation);
            }
        }
        finally
        {
            _warmUpGate.Release();
        }
    }

    public void MarkActivity() =>
        Interlocked.Exchange(ref _lastActivityUtcTicks, timeProvider.GetUtcNow().UtcTicks);

    public void CancelWarmUp()
    {
        try
        {
            Volatile.Read(ref _activeWarmUp)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private bool IsFresh(TimeSpan freshness)
    {
        var lastActivityTicks = Interlocked.Read(ref _lastActivityUtcTicks);
        if (lastActivityTicks == 0)
        {
            return false;
        }

        var elapsed = timeProvider.GetUtcNow() - new DateTimeOffset(lastActivityTicks, TimeSpan.Zero);
        return elapsed >= TimeSpan.Zero && elapsed < freshness;
    }

    public void Dispose()
    {
        CancelWarmUp();
        Interlocked.Exchange(ref _activeWarmUp, null)?.Dispose();
        _warmUpGate.Dispose();
        Client.Dispose();
    }
}
