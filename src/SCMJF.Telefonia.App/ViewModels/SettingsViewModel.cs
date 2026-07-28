using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Maintenance;
using SCMJF.Telefonia.Infrastructure.Windows;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class SettingsViewModel : OperationPageViewModel
{
    private const string ListenerTokenKey = "listener/token";
    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly IWindowsStartupService _startup;
    private readonly IDatabaseMaintenanceService _maintenance;
    private readonly ApplicationPaths _paths;
    private readonly ListenerConfigurationCoordinator _listenerConfiguration;
    private readonly ThemeService _themeService;

    [ObservableProperty] private string _listenAddress = "0.0.0.0";
    [ObservableProperty] private int _port = 8088;
    [ObservableProperty] private string _receiverAddress = "172.18.2.6";
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimized;
    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private bool _popupSoundEnabled = true;
    [ObservableProperty] private int _popupDurationSeconds;
    [ObservableProperty] private string _theme = "System";
    [ObservableProperty] private bool _requireToken;
    [ObservableProperty] private bool _receiverTokenConfigured;
    [ObservableProperty] private string? _newToken;
    [ObservableProperty] private int _correlationWindowHours = 12;
    [ObservableProperty] private int _logRetentionDays = 31;
    [ObservableProperty] private bool _automaticDailyBackup = true;
    [ObservableProperty] private int _backupRetentionDays = 30;
    [ObservableProperty] private string _durationFormat = "hh:mm:ss";

    public SettingsViewModel(
        ISettingsStore settingsStore,
        ISecretStore secretStore,
        IWindowsStartupService startup,
        IDatabaseMaintenanceService maintenance,
        ApplicationPaths paths,
        ListenerConfigurationCoordinator listenerConfiguration,
        ThemeService themeService)
    {
        _settingsStore = settingsStore;
        _secretStore = secretStore;
        _startup = startup;
        _maintenance = maintenance;
        _paths = paths;
        _listenerConfiguration = listenerConfiguration;
        _themeService = themeService;
        LoadValues(settingsStore.Current);
    }

    public override string Title => "Configurações";
    public IReadOnlyList<string> Themes { get; } = ["System", "Claro", "Escuro"];
    public IReadOnlyList<string> DurationFormats { get; } = ["hh:mm:ss", "compacto"];

    public override Task RefreshAsync(CancellationToken cancellationToken = default) => RunBusyAsync(async () =>
    {
        var settings = await _settingsStore.LoadAsync(cancellationToken);
        settings.ReceiverTokenConfigured = await _secretStore.ExistsAsync(ListenerTokenKey, cancellationToken);
        LoadValues(settings);
    });

    [RelayCommand]
    private Task SaveAsync() => RunBusyAsync(async () =>
    {
        var hasToken = ReceiverTokenConfigured;
        if (!string.IsNullOrWhiteSpace(NewToken))
        {
            await _secretStore.SaveAsync(ListenerTokenKey, NewToken);
            NewToken = null;
            hasToken = true;
        }

        if (RequireToken && !hasToken)
        {
            throw new InvalidOperationException("Informe um token antes de exigir token nos eventos.");
        }

        var settings = new TelefoniaSettings
        {
            ListenAddress = ListenAddress.Trim(),
            Port = Port,
            ReceiverAddress = ReceiverAddress.Trim(),
            StartWithWindows = StartWithWindows,
            StartMinimized = StartMinimized,
            MinimizeToTray = MinimizeToTray,
            PopupSoundEnabled = PopupSoundEnabled,
            PopupDurationSeconds = PopupDurationSeconds,
            Theme = Theme,
            RequireToken = RequireToken,
            ReceiverTokenConfigured = hasToken,
            CorrelationWindowHours = CorrelationWindowHours,
            LogRetentionDays = LogRetentionDays,
            AutomaticDailyBackup = AutomaticDailyBackup,
            BackupRetentionDays = BackupRetentionDays,
            NotificationsPaused = _settingsStore.Current.NotificationsPaused,
            DurationFormat = DurationFormat
        };
        settings.Validate();
        await _settingsStore.SaveAsync(settings);
        _startup.SetEnabled(StartWithWindows, Environment.ProcessPath ?? throw new InvalidOperationException("Executável atual não identificado."));
        await _listenerConfiguration.RefreshAsync(true);
        _themeService.Apply(Theme);
        DurationDisplay.FormatMode = DurationFormat;
        if (Application.Current.MainWindow?.DataContext is MainViewModel mainViewModel)
        {
            mainViewModel.MinimizeToTray = MinimizeToTray;
            mainViewModel.ListenerRunning = true;
            mainViewModel.ReceiverAddress = $"{ReceiverAddress}:{Port}";
        }
        ReceiverTokenConfigured = hasToken;
        StatusMessage = "Configurações salvas e receptor reiniciado com os novos dados.";
    });

    [RelayCommand]
    private async Task RemoveTokenAsync()
    {
        if (RequireToken)
        {
            ErrorMessage = "Desabilite a exigência de token antes de removê-lo.";
            return;
        }

        await RunBusyAsync(async () =>
        {
            await _secretStore.RemoveAsync(ListenerTokenKey);
            await _listenerConfiguration.RefreshAsync(false);
            ReceiverTokenConfigured = false;
            StatusMessage = "Token removido do armazenamento protegido.";
        });
    }

    [RelayCommand]
    private Task BackupNowAsync() => RunBusyAsync(async () =>
    {
        var path = await _maintenance.CreateBackupAsync();
        StatusMessage = $"Backup criado em {path}";
    });

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        var dialog = new OpenFileDialog { Title = "Selecionar backup do SCMJF Telefonia", Filter = "Banco SQLite (*.db)|*.db" };
        if (dialog.ShowDialog() != true || MessageBox.Show(
                "A restauração substituirá o banco atual após criar um backup preventivo. Feche outras janelas e confirme.",
                "Restaurar backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            await _maintenance.PrepareRestoreAsync(dialog.FileName, true);

            MessageBox.Show(
                "Backup validado e preparado. O aplicativo será encerrado; a restauração será aplicada no próximo início, antes de qualquer acesso ao banco.",
                "Restauração preparada", MessageBoxButton.OK, MessageBoxImage.Information);
            if (Application.Current is App app)
            {
                app.RequestExit();
            }
            else
            {
                Application.Current.Shutdown();
            }
        });
    }

    [RelayCommand]
    private void ConfigureFirewall()
    {
        if (MessageBox.Show(
                $"Será criada/atualizada uma regra de entrada TCP na porta {Port}, perfis Domínio/Privado, restrita aos IPs dos telefones cadastrados. O Windows solicitará elevação administrativa. Continuar?",
                "Configurar firewall", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var allowedIps = _listenerConfiguration.Current.AllowedSourceIps;
        if (allowedIps.Count == 0)
        {
            ErrorMessage = "Cadastre e habilite ao menos um telefone antes de configurar o firewall.";
            return;
        }

        var arguments = new List<string>
        {
            "-LocalPort", Port.ToString(CultureInfo.InvariantCulture), "-RemoteAddress"
        };
        arguments.AddRange(allowedIps);
        RunElevatedScript("configure-firewall.ps1", [.. arguments]);
        StatusMessage = "A configuração foi enviada ao Windows. Consulte a janela elevada para o resultado.";
    }

    [RelayCommand]
    private void RemoveFirewallRule()
    {
        if (MessageBox.Show("Remover somente a regra 'SCMJF Telefonia - Eventos Yealink'?", "Remover regra", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            RunElevatedScript("remove-firewall-rule.ps1");
        }
    }

    private static void RunElevatedScript(string scriptName, params string[] arguments)
    {
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "scripts", scriptName);
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException("O script de firewall não foi encontrado.", scriptPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Normal
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
        Process.Start(startInfo);
    }

    private void LoadValues(TelefoniaSettings settings)
    {
        ListenAddress = settings.ListenAddress;
        Port = settings.Port;
        ReceiverAddress = settings.ReceiverAddress;
        StartWithWindows = settings.StartWithWindows;
        StartMinimized = settings.StartMinimized;
        MinimizeToTray = settings.MinimizeToTray;
        PopupSoundEnabled = settings.PopupSoundEnabled;
        PopupDurationSeconds = settings.PopupDurationSeconds;
        Theme = settings.Theme;
        RequireToken = settings.RequireToken;
        ReceiverTokenConfigured = settings.ReceiverTokenConfigured;
        CorrelationWindowHours = settings.CorrelationWindowHours;
        LogRetentionDays = settings.LogRetentionDays;
        AutomaticDailyBackup = settings.AutomaticDailyBackup;
        BackupRetentionDays = settings.BackupRetentionDays;
        DurationFormat = settings.DurationFormat;
    }
}
