using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SCMJF.Telefonia.Listener;

public sealed class EmbeddedTelephonyListenerHostedService(
    TelephonyEventIngress ingress,
    IOptionsMonitor<TelephonyListenerOptions> options,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory) : IHostedService, ITelephonyListenerControl, IAsyncDisposable
{
    private WebApplication? _application;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await StartListenerAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            loggerFactory.CreateLogger<EmbeddedTelephonyListenerHostedService>().LogError(
                "O receptor HTTP não pôde ser iniciado; o aplicativo continuará disponível para diagnóstico. Tipo: {ExceptionType}",
                exception.GetType().Name);
        }
    }

    public async Task StartListenerAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (IsRunning)
            {
                return;
            }

            var currentOptions = options.CurrentValue;
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(EmbeddedTelephonyListenerHostedService).Assembly.GetName().Name
            });

            builder.Logging.ClearProviders();
            builder.Logging.AddProvider(new ForwardingLoggerProvider(loggerFactory));
            builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
            builder.WebHost.ConfigureKestrel(serverOptions =>
            {
                serverOptions.Listen(IPAddress.Parse(currentOptions.BindAddress), currentOptions.Port);
            });

            builder.Services.AddSingleton(ingress);
            builder.Services.AddSingleton(options);
            builder.Services.AddSingleton(timeProvider);

            var application = builder.Build();
            application.MapTelephonyListenerEndpoints();

            try
            {
                using var startupTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                startupTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                await application.StartAsync(startupTimeout.Token);
                _application = application;
                IsRunning = true;
                LastError = null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LastError = $"O receptor não iniciou em 5 segundos. Verifique se a porta {currentOptions.Port} está ocupada.";
                await application.DisposeAsync();
                throw new TimeoutException(LastError);
            }
            catch (Exception exception)
            {
                LastError = exception.Message;
                await application.DisposeAsync();
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
        => await StopListenerAsync(cancellationToken);

    public async Task StopListenerAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var application = _application;
            _application = null;
            if (application is not null)
            {
                try
                {
                    await application.StopAsync(cancellationToken);
                }
                finally
                {
                    IsRunning = false;
                    await application.DisposeAsync().AsTask().WaitAsync(cancellationToken);
                }
            }

            IsRunning = false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        var application = _application;
        _application = null;
        if (application is not null)
        {
            await application.DisposeAsync();
        }

        _gate.Dispose();
    }

    private sealed class ForwardingLoggerProvider(ILoggerFactory loggerFactory) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => loggerFactory.CreateLogger(categoryName);

        public void Dispose()
        {
        }
    }
}
