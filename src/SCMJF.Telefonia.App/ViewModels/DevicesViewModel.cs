using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Views;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class DevicesViewModel(ITelefoniaFacade facade) : OperationPageViewModel
{
    private bool _suppressEditorReload;

    [ObservableProperty] private DeviceItem? _selectedDevice;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _macAddress = string.Empty;
    [ObservableProperty] private string _ipAddress = string.Empty;
    [ObservableProperty] private string _localExtension = string.Empty;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _firmware;
    [ObservableProperty] private string _allowedSourceIp = string.Empty;
    [ObservableProperty] private string _answerCommand = "ANSWER";
    [ObservableProperty] private string _rejectCommand = "CANCEL";
    [ObservableProperty] private string _endCommand = "CALLEND";
    [ObservableProperty] private string _speakerCommand = "SPEAKER";
    [ObservableProperty] private string _okCommand = "OK";
    [ObservableProperty] private string _holdCommand = "F_HOLD";
    [ObservableProperty] private string _resumeCommand = "L1";
    [ObservableProperty] private bool _isEnabled = true;
    [ObservableProperty] private bool _includeTokenInUrls;

    public override string Title => "Telefones";
    public override TelephonyDataArea LiveRefreshAreas => TelephonyDataArea.Devices;
    public override TimeSpan? LiveRefreshInterval => TimeSpan.FromSeconds(5);
    public ObservableCollection<DeviceItem> Devices { get; } = [];

    public override Task RefreshAsync(CancellationToken cancellationToken = default)
        => RunBusyAsync(() => LoadAsync(SelectedDevice?.Id, cancellationToken: cancellationToken));

    public override Task RefreshLiveAsync(CancellationToken cancellationToken = default)
        => RunBusyAsync(() => LoadAsync(
            SelectedDevice?.Id,
            preserveEditor: true,
            cancellationToken: cancellationToken));

    private async Task LoadAsync(
        Guid? selectedId,
        bool preserveEditor = false,
        CancellationToken cancellationToken = default)
    {
        var devices = await facade.GetDevicesAsync(cancellationToken);
        ObservableCollectionSynchronizer.SynchronizeByKey(Devices, devices, device => device.Id);
        var selection = selectedId is { } id
            ? Devices.FirstOrDefault(item => item.Id == id)
            : preserveEditor
                ? null
                : Devices.FirstOrDefault();

        if (!preserveEditor)
        {
            SelectedDevice = selection;
            return;
        }

        _suppressEditorReload = true;
        try
        {
            SelectedDevice = selection;
        }
        finally
        {
            _suppressEditorReload = false;
        }
    }

    [RelayCommand]
    private void NewDevice()
    {
        SelectedDevice = null;
        Name = "Telefone Yealink";
        MacAddress = string.Empty;
        IpAddress = string.Empty;
        LocalExtension = string.Empty;
        Model = string.Empty;
        Firmware = string.Empty;
        AllowedSourceIp = string.Empty;
        AnswerCommand = "ANSWER";
        RejectCommand = "CANCEL";
        EndCommand = "CALLEND";
        SpeakerCommand = "SPEAKER";
        OkCommand = "OK";
        HoldCommand = "F_HOLD";
        ResumeCommand = "L1";
        IsEnabled = true;
        StatusMessage = "Preencha os dados do novo telefone.";
    }

    [RelayCommand]
    private Task SaveAsync() => RunBusyAsync(async () =>
    {
        Validate();
        var saved = await facade.SaveDeviceAsync(new DeviceEditModel(
            SelectedDevice?.Id, Name.Trim(), NormalizeMac(MacAddress), IpAddress.Trim(), LocalExtension.Trim(),
            Model?.Trim(), Firmware?.Trim(), AllowedSourceIp.Trim(), AnswerCommand.Trim(), RejectCommand.Trim(),
            EndCommand.Trim(), SpeakerCommand.Trim(), OkCommand.Trim(), HoldCommand.Trim(), ResumeCommand.Trim(),
            IsEnabled));
        StatusMessage = "Telefone salvo com sucesso.";
        await LoadAsync(saved.Id);
    });

    [RelayCommand]
    private async Task DeactivateAsync()
    {
        if (SelectedDevice is null || MessageBox.Show(
                $"Desativar o telefone {SelectedDevice.Name}? O histórico será preservado.",
                "Confirmar desativação", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var deviceId = SelectedDevice.Id;
        await RunBusyAsync(async () =>
        {
            await facade.DeactivateDeviceAsync(deviceId);
            StatusMessage = "Telefone desativado.";
            await LoadAsync(null);
        });
    }

    [RelayCommand]
    private Task TestConnectionAsync() => TestCommandAsync("OK", null);

    [RelayCommand]
    private Task TestSpeakerAsync() => TestCommandAsync("SPEAKER", null);

    [RelayCommand]
    private Task TestRejectAlternativeAsync() => TestCommandAsync("REJECT", "X");

    [RelayCommand]
    private async Task UpdateCredentialAsync()
    {
        if (SelectedDevice is null)
        {
            ErrorMessage = "Salve o telefone antes de cadastrar a credencial.";
            return;
        }

        var dialog = new CredentialWindow(SelectedDevice.Name) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var deviceId = SelectedDevice.Id;
        await RunBusyAsync(async () =>
        {
            await facade.SaveCredentialAsync(deviceId, dialog.UserName, dialog.Password);
            dialog.ClearPassword();
            StatusMessage = "Credencial protegida com DPAPI e atualizada.";
            await LoadAsync(deviceId);
        });
    }

    [RelayCommand]
    private async Task RemoveCredentialAsync()
    {
        if (SelectedDevice is null || !SelectedDevice.HasCredential)
        {
            ErrorMessage = "O telefone selecionado não possui credencial configurada.";
            return;
        }

        if (MessageBox.Show(
                $"Remover a credencial protegida de {SelectedDevice.Name}?",
                "Remover credencial", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        var deviceId = SelectedDevice.Id;
        await RunBusyAsync(async () =>
        {
            await facade.RemoveCredentialAsync(deviceId);
            StatusMessage = "Credencial removida do armazenamento protegido.";
            await LoadAsync(deviceId);
        });
    }

    [RelayCommand]
    private async Task ShowUrlsAsync()
    {
        if (SelectedDevice is null)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var urls = await facade.GenerateYealinkUrlsAsync(SelectedDevice.Id, IncludeTokenInUrls);
            new YealinkUrlsWindow(SelectedDevice.Name, urls) { Owner = Application.Current.MainWindow }.ShowDialog();
        });
    }

    partial void OnSelectedDeviceChanged(DeviceItem? value)
    {
        if (value is null || _suppressEditorReload)
        {
            return;
        }

        Name = value.Name;
        MacAddress = value.MacAddress;
        IpAddress = value.IpAddress;
        LocalExtension = value.LocalExtension;
        Model = value.Model;
        Firmware = value.Firmware;
        AllowedSourceIp = value.AllowedSourceIp;
        AnswerCommand = value.AnswerCommand;
        RejectCommand = value.RejectCommand;
        EndCommand = value.EndCommand;
        SpeakerCommand = value.SpeakerCommand;
        OkCommand = value.OkCommand;
        HoldCommand = value.HoldCommand;
        ResumeCommand = value.ResumeCommand;
        IsEnabled = value.IsEnabled;
    }

    private Task TestCommandAsync(string command, string? overrideCommand) => RunBusyAsync(async () =>
    {
        if (SelectedDevice is null)
        {
            throw new InvalidOperationException("Selecione um telefone.");
        }

        var result = await facade.SendCommandAsync(SelectedDevice.Id, null, command, overrideCommand);
        StatusMessage = result.Message;
        if (!result.Succeeded)
        {
            ErrorMessage = result.Message;
        }
    });

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(MacAddress) ||
            string.IsNullOrWhiteSpace(IpAddress) || string.IsNullOrWhiteSpace(LocalExtension))
        {
            throw new InvalidOperationException("Nome, MAC, IP e ramal são obrigatórios.");
        }

        if (!System.Net.IPAddress.TryParse(IpAddress, out _) || !System.Net.IPAddress.TryParse(AllowedSourceIp, out _))
        {
            throw new InvalidOperationException("Informe endereços IP válidos.");
        }

        var commands = new[]
        {
            AnswerCommand,
            RejectCommand,
            EndCommand,
            SpeakerCommand,
            OkCommand,
            HoldCommand,
            ResumeCommand
        };
        if (commands.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("Todos os comandos Action URI devem ser informados.");
        }

        if (commands.Any(command => command.Trim().Length > 50))
        {
            throw new InvalidOperationException("Os comandos Action URI devem ter no máximo 50 caracteres.");
        }
    }

    private static string NormalizeMac(string mac)
        => new(mac.Where(char.IsAsciiHexDigit).Select(char.ToUpperInvariant).ToArray());
}
