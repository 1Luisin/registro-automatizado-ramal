using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SCMJF.Telefonia.Listener.Tests;

internal sealed class ListenerTestHost : IAsyncDisposable
{
    private readonly IWebHost _host;

    private ListenerTestHost(
        IWebHost host,
        HttpClient client,
        RecordingIncomingEventStore store,
        RecordingIncomingEventProcessor processor,
        RecordingLoggerProvider logs)
    {
        _host = host;
        Client = client;
        Store = store;
        Processor = processor;
        Logs = logs;
    }

    public HttpClient Client { get; }

    public RecordingIncomingEventStore Store { get; }

    public RecordingIncomingEventProcessor Processor { get; }

    public RecordingLoggerProvider Logs { get; }

    public static async Task<ListenerTestHost> StartAsync(
        Action<TelephonyListenerOptions>? configure = null,
        string remoteIp = "172.18.93.168",
        CancellationToken cancellationToken = default)
    {
        var store = new RecordingIncomingEventStore();
        var processor = new RecordingIncomingEventProcessor();
        var logs = new RecordingLoggerProvider();
        var parsedRemoteIp = IPAddress.Parse(remoteIp);

        var builder = new WebHostBuilder()
            .UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddLogging(logging =>
                {
                    logging.SetMinimumLevel(LogLevel.Trace);
                    logging.AddProvider(logs);
                });
                services.AddSingleton<IIncomingEventStore>(store);
                services.AddSingleton<IIncomingEventProcessor>(processor);
                services.AddTelephonyListener(options =>
                {
                    options.AllowedSourceIps = ["172.18.93.168"];
                    configure?.Invoke(options);
                });
            })
            .Configure(application =>
            {
                application.Use(async (context, next) =>
                {
                    context.Connection.RemoteIpAddress = parsedRemoteIp;
                    await next(context);
                });
                application.UseRouting();
                application.UseEndpoints(endpoints => endpoints.MapTelephonyListenerEndpoints());
            });

        var host = builder.Build();
        await host.StartAsync(cancellationToken);
        return new ListenerTestHost(host, host.GetTestClient(), store, processor, logs);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
        Processor.Dispose();
    }
}

internal sealed class RecordingIncomingEventStore : IIncomingEventStore
{
    private readonly ConcurrentDictionary<Guid, IncomingTelephonyEvent> _events = new();
    private readonly ConcurrentDictionary<Guid, string> _states = new();

    public IReadOnlyCollection<IncomingTelephonyEvent> Events => _events.Values.ToArray();

    public ValueTask SaveReceivedAsync(
        IncomingTelephonyEvent incomingEvent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _events[incomingEvent.Id] = incomingEvent;
        _states[incomingEvent.Id] = "Received";
        return ValueTask.CompletedTask;
    }

    public ValueTask MarkProcessedAsync(
        Guid incomingEventId,
        DateTimeOffset processedAtUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _states[incomingEventId] = "Processed";
        return ValueTask.CompletedTask;
    }

    public ValueTask MarkFailedAsync(
        Guid incomingEventId,
        DateTimeOffset processedAtUtc,
        string failureCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _states[incomingEventId] = $"Failed:{failureCode}";
        return ValueTask.CompletedTask;
    }
}

internal sealed class RecordingIncomingEventProcessor : IIncomingEventProcessor, IDisposable
{
    private readonly ConcurrentQueue<IncomingTelephonyEvent> _events = new();
    private readonly SemaphoreSlim _received = new(0);

    public IReadOnlyCollection<IncomingTelephonyEvent> Events => _events.ToArray();

    public ValueTask ProcessAsync(
        IncomingTelephonyEvent incomingEvent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(incomingEvent);
        _received.Release();
        return ValueTask.CompletedTask;
    }

    public async Task WaitForCountAsync(int expectedCount, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        while (_events.Count < expectedCount)
        {
            await _received.WaitAsync(timeout.Token);
        }
    }

    public void Dispose() => _received.Dispose();
}

internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public IReadOnlyCollection<string> Messages => _messages.ToArray();

    public ILogger CreateLogger(string categoryName) => new RecordingLogger(categoryName, _messages);

    public void Dispose()
    {
    }

    private sealed class RecordingLogger(
        string categoryName,
        ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            messages.Enqueue($"{categoryName}: {formatter(state, exception)}");
        }
    }
}
