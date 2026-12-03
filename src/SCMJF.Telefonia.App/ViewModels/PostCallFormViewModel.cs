using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.ViewModels;

public sealed partial class PostCallFormViewModel : ObservableObject
{
    private readonly ITelefoniaFacade _facade;
    private readonly Action _close;

    [ObservableProperty] private string _registration = string.Empty;
    [ObservableProperty] private string _sector = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteAssistance))]
    private string _attendanceType = AttendanceTypeOptions.VoiceOnly;
    [ObservableProperty] private string _ipOrCode = string.Empty;
    [ObservableProperty] private string _report = string.Empty;
    [ObservableProperty] private string _service = string.Empty;
    [ObservableProperty] private string _performedService = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public PostCallFormViewModel(
        PostCallContext context,
        PostCallFormOptions options,
        ITelefoniaFacade facade,
        Action close)
    {
        Context = context;
        Options = options;
        _facade = facade;
        _close = close;
    }

    public PostCallContext Context { get; }
    public PostCallFormOptions Options { get; }
    public IReadOnlyList<string> AttendanceTypes => AttendanceTypeOptions.All;
    public bool IsRemoteAssistance => AttendanceType is AttendanceTypeOptions.Vnc or AttendanceTypeOptions.AnyDesk;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    partial void OnAttendanceTypeChanged(string value)
    {
        if (!IsRemoteAssistance)
        {
            IpOrCode = string.Empty;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = null;
        var validationError = Validate();
        if (validationError is not null)
        {
            ErrorMessage = validationError;
            return;
        }

        IsBusy = true;
        try
        {
            await _facade.SavePostCallRecordAsync(new PostCallRecordInput(
                Context.CallId,
                Registration,
                Sector,
                AttendanceType,
                IsRemoteAssistance ? IpOrCode : null,
                Report,
                Service,
                PerformedService));
            _close();
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Close() => _close();

    private string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Registration)) return "Informe a matrícula de quem ligou.";
        if (string.IsNullOrWhiteSpace(Sector)) return "Informe o setor de quem ligou.";
        if (!AttendanceTypes.Contains(AttendanceType, StringComparer.Ordinal)) return "Selecione o tipo de atendimento.";
        if (IsRemoteAssistance && string.IsNullOrWhiteSpace(IpOrCode)) return "Informe o IP/CÓDIGO do acesso remoto.";
        if (IpOrCode.Any(value => !char.IsDigit(value) && value != '.')) return "IP/CÓDIGO aceita somente números e pontos.";
        if (string.IsNullOrWhiteSpace(Report)) return "Preencha o relato do usuário.";
        if (string.IsNullOrWhiteSpace(Service)) return "Informe o serviço executado.";
        if (string.IsNullOrWhiteSpace(PerformedService)) return "Descreva o serviço realizado.";
        return null;
    }
}
