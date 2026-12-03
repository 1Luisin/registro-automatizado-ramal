using System.Net;
using SCMJF.Telefonia.Infrastructure.Yealink;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class YealinkCommandChannelTests
{
    [Fact]
    public async Task WarmUpUsesRealGetPathAndRefreshesAfterFreshnessExpires()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var handler = new RecordingHandler();
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero));
        using var channel = new YealinkCommandChannel(
            "admin",
            "secret",
            new HttpClient(handler),
            time);
        var uri = new Uri("http://172.18.93.168/servlet?key=SCMJF_WARMUP");

        await channel.WarmUpAsync(
            uri,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(15),
            cancellationToken);
        time.Advance(TimeSpan.FromSeconds(10));
        await channel.WarmUpAsync(
            uri,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(15),
            cancellationToken);
        time.Advance(TimeSpan.FromSeconds(6));
        await channel.WarmUpAsync(
            uri,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(15),
            cancellationToken);

        Assert.Equal([HttpMethod.Get, HttpMethod.Get], handler.Methods);
    }

    [Fact]
    public async Task RealCommandCanCancelAnInProgressWarmUp()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var handler = new BlockingHandler();
        using var channel = new YealinkCommandChannel(
            "admin",
            "secret",
            new HttpClient(handler),
            TimeProvider.System);

        var warmUp = channel.WarmUpAsync(
            new Uri("http://172.18.93.168/servlet?key=SCMJF_WARMUP"),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(15),
            cancellationToken);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);

        channel.CancelWarmUp();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => warmUp);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpMethod> Methods { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Methods.Add(request.Method);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class BlockingHandler : HttpMessageHandler
    {
        public TaskCompletionSource<bool> Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Started.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("A requisição bloqueada deveria ter sido cancelada.");
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan value) => _utcNow += value;
    }
}
