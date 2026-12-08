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
using SCMJF.Telefonia.Infrastructure.Oracle;
using SCMJF.Telefonia.Infrastructure.Windows;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class SettingsViewModel : OperationPageViewModel
{
    private const string ListenerTokenKey = "listener/token";
    private static readonly Guid SoundPreviewId = new("A7EFB13F-3029-4233-ACAE-449F9208B2FB");
    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly IWindowsStartupService _startup;
    private readonly IDatabaseMaintenanceService _maintenance;
    private readonly ApplicationPaths _paths;
    private readonly ListenerConfigurationCoordinator _listenerConfiguration;
    private readonly ThemeService _themeService;
    private readonly IOracleCatalogReader _oracleCatalogReader;
    private readonly IIncomingCallSoundPlayer _soundPlayer;

    [ObservableProperty] private string _listenAddress = "0.0.0.0";
    [ObservableProperty] private int _port = 8088;
    [ObservableProperty] private string _receiverAddress = "172.18.2.6";
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimized;
    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private bool _popupSoundEnabled = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomPopupSound))]
    private string _popupSoundPath = string.Empty;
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
    [ObservableProperty] private bool _oracleCatalogEnabled;
    [ObservableProperty] private string _oracleDataSource = "bd01:1521/prd";
    [ObservableProperty] private string _oracleUserId = "DBAMV";
    [ObservableProperty] private bool _oraclePasswordConfigured;
    [ObservableProperty] private string? _newOraclePassword;
    [ObservableProperty] private bool _oracleServiceOrderWriteEnabled;
    [ObservableProperty] private int _oracleDefaultOfficeId = 29;

    public SettingsViewModel(
        ISettingsStore settingsStore,
        ISecretStore secretStore,
        IWindowsStartupService startup,
        IDatabaseMaintenanceService maintenance,
        ApplicationPaths paths,
        ListenerConfigurationCoordinator listenerConfiguration,
        ThemeService themeService,
        IOracleCatalogReader oracleCatalogReader,
        IIncomingCallSoundPlayer soundPlayer)
    {
        _settingsStore = settingsStore;
        _secretStore = secretStore;
        _startup = startup;
        _maintenance = maintenance;
        _paths = paths;
        _listenerConfiguration = listenerConfiguration;
        _themeService = themeService;
        _oracleCatalogReader = oracleCatalogReader;
        _soundPlayer = soundPlayer;
        LoadValues(settingsStore.Current);
    }

    public override string Title => "Configurações";
    public IReadOnlyList<string> Themes { get; } = ["System", "Claro", "Escuro"];
    public IReadOnlyList<string> DurationFormats { get; } = ["hh:mm:ss", "compacto"];
    public bool HasCustomPopupSound => !string.IsNullOrWhiteSpace(PopupSoundPath);

    public override Task RefreshAsync(CancellationToken cancellationToken = default) => RunBusyAsync(async () =>
    {
        var settings = await _settingsStore.LoadAsync(cancellationToken);
        settings.ReceiverTokenConfigured = await _secretStore.ExistsAsync(ListenerTokenKey, cancellationToken);
        settings.OraclePasswordConfigured = await _secretStore.ExistsAsync(
            OracleCatalogCredentials.PasswordSecretKey,
            cancellationToken);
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

        var hasOraclePassword = OraclePasswordConfigured;
        if (!string.IsNullOrWhiteSpace(NewOraclePassword))
        {
            await _secretStore.SaveAsync(
                OracleCatalogCredentials.PasswordSecretKey,
                NewOraclePassword);
            NewOraclePassword = null;
            hasOraclePassword = true;
        }

        if (OracleCatalogEnabled && !hasOraclePassword)
        {
            throw new InvalidOperationException("Informe a senha do usuário Oracle antes de ativar os catálogos.");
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
            PopupSoundPath = PopupSoundPath.Trim(),
            PopupDurationSeconds = PopupDurationSeconds,
            Theme = Theme,
            RequireToken = RequireToken,
            ReceiverTokenConfigured = hasToken,
            CorrelationWindowHours = CorrelationWindowHours,
            LogRetentionDays = LogRetentionDays,
            AutomaticDailyBackup = AutomaticDailyBackup,
            BackupRetentionDays = BackupRetentionDays,
            NotificationsPaused = _settingsStore.Current.NotificationsPaused,
            DurationFormat = DurationFormat,
            OracleCatalogEnabled = OracleCatalogEnabled,
            OracleDataSource = OracleDataSource.Trim(),
            OracleUserId = OracleUserId.Trim(),
            OraclePasswordConfigured = hasOraclePassword,
            OracleServiceOrderWriteEnabled = OracleServiceOrderWriteEnabled,
            OracleDefaultOfficeId = OracleDefaultOfficeId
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
        OraclePasswordConfigured = hasOraclePassword;
        StatusMessage = "Configurações salvas. O receptor e os catálogos foram atualizados.";
    });

    [RelayCommand]
    private void ChoosePopupSound()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Escolher toque de chamada",
            Filter = "Arquivos de áudio|*.mp3;*.wav;*.wma;*.m4a;*.aac|MP3|*.mp3|WAV|*.wav|Todos os arquivos|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (File.Exists(PopupSoundPath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(PopupSoundPath);
            dialog.FileName = Path.GetFileName(PopupSoundPath);
        }

        if (dialog.ShowDialog() == true)
        {
            if (!TelefoniaSettings.IsSupportedPopupSound(dialog.FileName))
            {
                ErrorMessage = "Escolha um arquivo MP3, WAV, WMA, M4A ou AAC.";
                return;
            }

            PopupSoundPath = dialog.FileName;
            ErrorMessage = null;
            StatusMessage = "Toque selecionado. Use Testar som e depois salve as configurações.";
        }
    }

    [RelayCommand]
    private void TestPopupSound()
    {
        ErrorMessage = null;
        var playback = _soundPlayer.Play(SoundPreviewId, PopupSoundPath);
        StatusMessage = playback == IncomingCallSoundPlayback.Fallback
            ? "O arquivo não pôde ser reproduzido; foi usado o som padrão."
            : "Prévia do toque reproduzida.";
    }

    [RelayCommand]
    private void UseDefaultPopupSound()
    {
        _soundPlayer.StopPlayback(SoundPreviewId);
        PopupSoundPath = string.Empty;
        ErrorMessage = null;
        StatusMessage = "O som padrão do Windows será usado nas próximas chamadas.";
    }

    [RelayCommand]
    private Task TestOracleCatalogAsync() => RunBusyAsync(async () =>
    {
        var password = !string.IsNullOrWhiteSpace(NewOraclePassword)
            ? NewOraclePassword
            : await _secretStore.GetAsync(OracleCatalogCredentials.PasswordSecretKey);
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Informe a senha do usuário Oracle para testar a conexão.");
        }

        var catalog = await _oracleCatalogReader.ReadAsync(
            OracleDataSource.Trim(),
            OracleUserId.Trim(),
            password);
        StatusMessage =
            $"Oracle validado em modo somente leitura: {catalog.Registrations.Count} matrículas, " +
            $"{catalog.Sectors.Count} setores e {catalog.Localities.Count} localidades.";
    });

    [RelayCommand]
    private async Task RemoveOraclePasswordAsync()
    {
        if (OracleCatalogEnabled)
        {
            ErrorMessage = "Desative os catálogos Oracle antes de remover a credencial.";
            return;
        }

        await RunBusyAsync(async () =>
        {
            await _secretStore.RemoveAsync(OracleCatalogCredentials.PasswordSecretKey);
            NewOraclePassword = null;
            OraclePasswordConfigured = false;
            StatusMessage = "Credencial Oracle removida do armazenamento protegido.";
        });
    }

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
        PopupSoundPath = settings.PopupSoundPath ?? string.Empty;
        PopupDurationSeconds = settings.PopupDurationSeconds;
        Theme = settings.Theme;
        RequireToken = settings.RequireToken;
        ReceiverTokenConfigured = settings.ReceiverTokenConfigured;
        CorrelationWindowHours = settings.CorrelationWindowHours;
        LogRetentionDays = settings.LogRetentionDays;
        AutomaticDailyBackup = settings.AutomaticDailyBackup;
        BackupRetentionDays = settings.BackupRetentionDays;
        DurationFormat = settings.DurationFormat;
        OracleCatalogEnabled = settings.OracleCatalogEnabled;
        OracleDataSource = settings.OracleDataSource;
        OracleUserId = settings.OracleUserId;
        OraclePasswordConfigured = settings.OraclePasswordConfigured;
        OracleServiceOrderWriteEnabled = settings.OracleServiceOrderWriteEnabled;
        OracleDefaultOfficeId = settings.OracleDefaultOfficeId;
    }
}
