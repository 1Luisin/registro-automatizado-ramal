using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using SCMJF.Telefonia.App.Behaviors;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.DependencyInjection;
using SCMJF.Telefonia.Infrastructure.Maintenance;
using SCMJF.Telefonia.Infrastructure.Security;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App;

public partial class App : Application
{
    private static readonly TimeSpan HostStopTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan HostDisposeTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ForcedProcessExitDelay = TimeSpan.FromSeconds(12);
    private const string SingleInstanceMutexName = "Local\\SCMJF.Telefonia.SingleInstance";
    private IHost? _host;
    private Mutex? _singleInstanceMutex;
    private FileStream? _singleInstanceFileLock;
    private bool _ownsSingleInstanceMutex;
    private TrayIconService? _tray;
    private IncomingCallPopupManager? _popupManager;
    private PostCallPopupManager? _postCallPopupManager;
    private WindowsCallAudioActivityService? _callAudioActivityService;
    private int _exitRequested;
    private int _processResourcesReleased;
    private int _exitWatchdogStarted;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out var isFirstInstance);
        _ownsSingleInstanceMutex = isFirstInstance;
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "O SCMJF Telefonia já está em execução. Procure o ícone na bandeja do Windows.",
                "SCMJF Telefonia", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(2);
            return;
        }

        var paths = new ApplicationPaths();
        paths.EnsureCreated();
        try
        {
            _singleInstanceFileLock = new FileStream(
                Path.Combine(paths.RootDirectory, "instance.lock"),
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException)
        {
            MessageBox.Show(
                "O SCMJF Telefonia já está usando o banco local em outra sessão do Windows.",
                "SCMJF Telefonia", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(2);
            return;
        }

        var settingsStore = new JsonSettingsStore(paths);
        TelefoniaSettings currentSettings;
        try
        {
            currentSettings = await settingsStore.LoadAsync();
        }
        catch (Exception)
        {
            currentSettings = new TelefoniaSettings();
        }

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(paths.LogDirectory, "telefonia-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: currentSettings.LogRetentionDays,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: 20 * 1024 * 1024,
                shared: false,
                formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            Log.Information("Iniciando SCMJF Telefonia");
            try
            {
                using var startupMaintenance = new SqliteMaintenanceService(paths);
                if (await startupMaintenance.ApplyPendingRestoreAsync())
                {
                    Log.Information("Restauração pendente aplicada antes da abertura do banco local");
                }
            }
            catch (InvalidDataException exception)
            {
                var safe = SensitiveDataSanitizer.SanitizeException(exception);
                Log.Error("Restauração pendente inválida foi isolada: {Error}", safe);
                MessageBox.Show(
                    $"A restauração pendente era inválida e foi isolada. O banco atual será mantido.\n\n{safe}",
                    "Restauração não aplicada", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            currentSettings = await settingsStore.LoadAsync();
            var secretStore = new DpapiSecretStore(paths);
            var listenerToken = await secretStore.GetAsync("listener/token");
            var initialListenerOptions = new TelephonyListenerOptions
            {
                BindAddress = currentSettings.ListenAddress,
                Port = currentSettings.Port,
                EnforceSourceIpValidation = true,
                AllowedSourceIps = ["172.18.93.168"],
                RequireToken = currentSettings.RequireToken,
                Token = listenerToken
            };
            var runtimeListenerOptions = new RuntimeTelephonyListenerOptionsMonitor(initialListenerOptions);

            var builder = Host.CreateApplicationBuilder(e.Args);
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddTelefoniaInfrastructure(paths);
            builder.Services.AddSingleton<ISettingsStore>(_ => settingsStore);
            builder.Services.AddSingleton<ISecretStore>(_ => secretStore);
            builder.Services.AddSerilog();
            builder.Services.AddEmbeddedTelephonyListener(options =>
            {
                options.BindAddress = initialListenerOptions.BindAddress;
                options.Port = initialListenerOptions.Port;
                options.EnforceSourceIpValidation = initialListenerOptions.EnforceSourceIpValidation;
                options.AllowedSourceIps = [.. initialListenerOptions.AllowedSourceIps];
                options.RequireToken = initialListenerOptions.RequireToken;
                options.Token = initialListenerOptions.Token;
            });
            builder.Services.AddSingleton(runtimeListenerOptions);
            builder.Services.AddSingleton<IOptionsMonitor<TelephonyListenerOptions>>(runtimeListenerOptions);
            builder.Services.AddSingleton<ListenerConfigurationCoordinator>();
            builder.Services.AddHttpClient("ListenerHealth", client => client.Timeout = TimeSpan.FromSeconds(3));
            RegisterPresentation(builder.Services);

            _host = builder.Build();
            await _host.Services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
            await _host.Services.GetRequiredService<ListenerConfigurationCoordinator>().RefreshAsync(false);
            DurationDisplay.FormatMode = currentSettings.DurationFormat;
            _host.Services.GetRequiredService<ThemeService>().Apply(currentSettings.Theme);

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            var mainViewModel = _host.Services.GetRequiredService<MainViewModel>();
            // Assina alterações de dados e chamadas antes de iniciar o listener para não
            // perder INCOMING/ESTABLISHED durante a pequena janela de inicialização.
            _popupManager = _host.Services.GetRequiredService<IncomingCallPopupManager>();
            _postCallPopupManager = _host.Services.GetRequiredService<PostCallPopupManager>();
            _callAudioActivityService = _host.Services.GetRequiredService<WindowsCallAudioActivityService>();

            await _host.StartAsync();
            var listener = _host.Services.GetRequiredService<ITelephonyListenerControl>();
            mainViewModel.ListenerRunning = listener.IsRunning;
            mainViewModel.ReceiverAddress = $"{currentSettings.ReceiverAddress}:{currentSettings.Port}";
            mainViewModel.MinimizeToTray = currentSettings.MinimizeToTray;

            _tray = _host.Services.GetRequiredService<TrayIconService>();
            _tray.Initialize();

            var startMinimized = currentSettings.StartMinimized || e.Args.Any(value => value.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            if (!startMinimized) mainWindow.Show();
            if (!listener.IsRunning)
            {
                _tray.ShowBalloon(
                    "Receptor HTTP parado",
                    "A porta configurada pode estar ocupada. Abra Diagnóstico para verificar.",
                    System.Windows.Forms.ToolTipIcon.Warning);
            }

            _ = mainViewModel.CurrentPage.RefreshAsync();
        }
        catch (Exception exception)
        {
            var safe = SensitiveDataSanitizer.SanitizeException(exception);
            Log.Fatal("Falha fatal durante a inicialização: {Error}", safe);
            MessageBox.Show(
                $"O SCMJF Telefonia não pôde iniciar.\n\n{safe}\n\nConsulte os logs em:\n{paths.LogDirectory}",
                "Falha na inicialização", MessageBoxButton.OK, MessageBoxImage.Error);
            RequestExit(1);
        }
    }

    public void RequestExit(int exitCode = 0)
    {
        if (Interlocked.CompareExchange(ref _exitRequested, 1, 0) != 0)
        {
            return;
        }

        // A salvaguarda nasce antes do despacho para também cobrir uma UI
        // bloqueada que aceite a operação, mas nunca consiga executá-la.
        StartExitWatchdog(exitCode);

        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            ReleaseProcessResources();
            Environment.Exit(exitCode);
        }

        try
        {
            // Sempre agenda a saída para que um clique no menu da bandeja termine
            // antes de o NotifyIcon e seu menu serem descartados.
            _ = Dispatcher.BeginInvoke(
                DispatcherPriority.Send,
                new Action(() => _ = ExitApplicationAsync(exitCode)));
        }
        catch (InvalidOperationException)
        {
            ReleaseProcessResources();
            Environment.Exit(exitCode);
        }
    }

    private async Task ExitApplicationAsync(int exitCode)
    {
        var hostCleanupSucceeded = true;
        try
        {
            Log.Information("Solicitação de saída recebida; iniciando encerramento ordenado");

            if (MainWindow is MainWindow mainWindow)
            {
                mainWindow.PrepareForApplicationExit();
                await WindowMotion.HideAsync(mainWindow);
            }

            _popupManager?.Dispose();
            _popupManager = null;
            _callAudioActivityService?.Dispose();
            _callAudioActivityService = null;
            _tray?.Dispose();
            _tray = null;

            var host = _host;
            _host = null;
            if (host is not null)
            {
                hostCleanupSucceeded = await StopAndDisposeHostAsync(host);
            }

            Log.Information("Encerramento ordenado concluído; finalizando processo");
        }
        catch (Exception exception)
        {
            hostCleanupSucceeded = false;
            Log.Error(
                "Falha durante o encerramento ordenado: {ExceptionType}",
                exception.GetType().Name);
        }
        finally
        {
            if (!hostCleanupSucceeded)
            {
                Log.Error("O encerramento ordenado falhou; finalizando o processo imediatamente");
                ReleaseProcessResources();
                Environment.Exit(exitCode);
            }

            try
            {
                Shutdown(exitCode);
            }
            catch (InvalidOperationException)
            {
                ReleaseProcessResources();
                Environment.Exit(exitCode);
            }
        }
    }

    private static async Task<bool> StopAndDisposeHostAsync(IHost host)
    {
        var stopTimedOut = false;
        var stopSucceeded = false;
        using (var cancellation = new CancellationTokenSource(HostStopTimeout))
        {
            try
            {
                await Task.Run(
                        async () => await host.StopAsync(cancellation.Token).ConfigureAwait(false))
                    .WaitAsync(HostStopTimeout + TimeSpan.FromSeconds(1));
                stopSucceeded = true;
                Log.Information("Serviços em segundo plano encerrados");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                stopTimedOut = true;
                Log.Warning("Tempo limite excedido ao parar serviços em segundo plano");
            }
            catch (TimeoutException)
            {
                stopTimedOut = true;
                Log.Warning("Serviços em segundo plano não responderam ao prazo de encerramento");
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "Falha ao parar serviços em segundo plano: {ExceptionType}",
                    exception.GetType().Name);
            }
        }

        if (stopTimedOut)
        {
            return false;
        }

        var disposeSucceeded = false;
        try
        {
            await Task.Run(async () =>
                {
                    if (host is IAsyncDisposable asyncDisposable)
                    {
                        await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        host.Dispose();
                    }
                })
                .WaitAsync(HostDisposeTimeout);
            disposeSucceeded = true;
            Log.Information("Recursos do host liberados");
        }
        catch (TimeoutException)
        {
            Log.Warning("Tempo limite excedido ao liberar recursos do host");
        }
        catch (Exception exception)
        {
            Log.Warning(
                "Falha ao liberar recursos do host: {ExceptionType}",
                exception.GetType().Name);
        }

        return stopSucceeded && disposeSucceeded;
    }

    private static void RegisterPresentation(IServiceCollection services)
    {
        services.AddSingleton<ITelefoniaFacade, TelefoniaFacade>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<ActiveCallsViewModel>();
        services.AddSingleton<DevicesViewModel>();
        services.AddSingleton<ContactsViewModel>();
        services.AddSingleton<DiagnosticsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<DashboardViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<HistoryViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<ActiveCallsViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<DevicesViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<ContactsViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<DiagnosticsViewModel>());
        services.AddSingleton<PageViewModel>(provider => provider.GetRequiredService<SettingsViewModel>());
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<IIncomingCallSoundPlayer, IncomingCallSoundPlayer>();
        services.AddSingleton<ICallAudioDuckingController, WindowsAudioDuckingController>();
        services.AddSingleton<WindowsCallAudioActivityService>();
        services.AddSingleton<IncomingCallPopupManager>();
        services.AddSingleton<PostCallPopupManager>();
        services.AddSingleton<ThemeService>();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var safe = SensitiveDataSanitizer.SanitizeException(e.Exception);
        Log.Error("Erro não tratado na interface: {Error}", safe);
        MessageBox.Show($"Ocorreu uma falha inesperada.\n\n{safe}", "SCMJF Telefonia", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(
            "Erro assíncrono não observado: {Error}",
            SensitiveDataSanitizer.SanitizeException(e.Exception));
        e.SetObserved();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _popupManager?.Dispose();
        _popupManager = null;
        _callAudioActivityService?.Dispose();
        _callAudioActivityService = null;
        _tray?.Dispose();
        _tray = null;
        StartExitWatchdog(e.ApplicationExitCode);
        ReleaseProcessResources();
        base.OnExit(e);
    }

    private void ReleaseProcessResources()
    {
        if (Interlocked.Exchange(ref _processResourcesReleased, 1) != 0)
        {
            return;
        }

        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        _singleInstanceFileLock?.Dispose();
        _singleInstanceFileLock = null;
        if (_ownsSingleInstanceMutex)
        {
            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // O watchdog finalizará o processo e o sistema liberará o handle.
            }
        }

        _ownsSingleInstanceMutex = false;
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        Log.CloseAndFlush();
    }

    private void StartExitWatchdog(int exitCode)
    {
        if (Interlocked.Exchange(ref _exitWatchdogStarted, 1) != 0)
        {
            return;
        }

        var watchdog = new Thread(() =>
        {
            Thread.Sleep(ForcedProcessExitDelay);
            Environment.Exit(exitCode);
        })
        {
            IsBackground = true,
            Name = "SCMJF.Telefonia.ExitWatchdog"
        };
        watchdog.Start();
    }
}
