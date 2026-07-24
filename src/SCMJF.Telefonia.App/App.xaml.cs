using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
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
    private const string SingleInstanceMutexName = "Local\\SCMJF.Telefonia.SingleInstance";
    private IHost? _host;
    private Mutex? _singleInstanceMutex;
    private FileStream? _singleInstanceFileLock;
    private bool _ownsSingleInstanceMutex;
    private TrayIconService? _tray;
    private IncomingCallPopupManager? _popupManager;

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

            await _host.StartAsync();
            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            var mainViewModel = _host.Services.GetRequiredService<MainViewModel>();
            var listener = _host.Services.GetRequiredService<ITelephonyListenerControl>();
            mainViewModel.ListenerRunning = listener.IsRunning;
            mainViewModel.ReceiverAddress = $"{currentSettings.ReceiverAddress}:{currentSettings.Port}";
            mainViewModel.MinimizeToTray = currentSettings.MinimizeToTray;

            _tray = _host.Services.GetRequiredService<TrayIconService>();
            _tray.Initialize();
            _popupManager = _host.Services.GetRequiredService<IncomingCallPopupManager>();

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
            Shutdown(1);
        }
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
        services.AddSingleton<IncomingCallPopupManager>();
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
        Log.Information("Encerrando SCMJF Telefonia");
        _popupManager?.Dispose();
        _tray?.Dispose();
        if (_host is not null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try { _host.StopAsync(timeout.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { Log.Warning("Tempo limite excedido durante o encerramento"); }
            _host.Dispose();
        }

        _singleInstanceFileLock?.Dispose();
        if (_ownsSingleInstanceMutex) _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
