using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.ViewModels;

public sealed partial class PostCallFormViewModel : ObservableObject
{
    private const int MaximumVisibleSuggestions = 80;
    private readonly ITelefoniaFacade _facade;
    private readonly Action _close;

    [ObservableProperty] private string _registration = string.Empty;
    [ObservableProperty] private string? _selectedRegistration;
    [ObservableProperty] private IReadOnlyList<string> _registrationSuggestions = [];
    [ObservableProperty] private string _sector = string.Empty;
    [ObservableProperty] private string? _selectedSector;
    [ObservableProperty] private IReadOnlyList<string> _sectorSuggestions = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteAssistance))]
    private string _attendanceType = AttendanceTypeOptions.VoiceOnly;
    [ObservableProperty] private string _ipOrCode = string.Empty;
    [ObservableProperty] private string _report = string.Empty;
    [ObservableProperty] private string _locality = string.Empty;
    [ObservableProperty] private string? _selectedLocality;
    [ObservableProperty] private IReadOnlyList<string> _localitySuggestions = [];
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
        RefreshRegistrationSuggestions();
        RefreshSectorSuggestions();
        RefreshLocalitySuggestions();
    }

    public PostCallContext Context { get; }
    public PostCallFormOptions Options { get; }
    public IReadOnlyList<string> AttendanceTypes => AttendanceTypeOptions.All;
    public bool IsRemoteAssistance => AttendanceType is AttendanceTypeOptions.Vnc or AttendanceTypeOptions.AnyDesk;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    partial void OnRegistrationChanged(string value)
    {
        if (string.Equals(value, SelectedRegistration, StringComparison.Ordinal))
        {
            return;
        }

        SelectedRegistration = null;
        RefreshRegistrationSuggestions();
    }

    partial void OnSelectedRegistrationChanged(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Registration = value;
        }
    }

    partial void OnSectorChanged(string value)
    {
        if (string.Equals(value, SelectedSector, StringComparison.Ordinal))
        {
            return;
        }

        SelectedSector = null;
        RefreshSectorSuggestions();
        ClearLocalityWhenSectorChanges();
    }

    partial void OnSelectedSectorChanged(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Sector = value;
        }

        ClearLocalityWhenSectorChanges();
        RefreshLocalitySuggestions();
    }

    partial void OnLocalityChanged(string value)
    {
        if (string.Equals(value, SelectedLocality, StringComparison.Ordinal))
        {
            return;
        }

        SelectedLocality = null;
        RefreshLocalitySuggestions();
    }

    partial void OnSelectedLocalityChanged(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Locality = value;
        }
    }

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
                Locality,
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
        if (!TryGetSelectedLocality(out _)) return "Selecione uma localidade vinculada ao setor informado.";
        if (string.IsNullOrWhiteSpace(PerformedService)) return "Descreva o serviço realizado.";
        return null;
    }

    private void RefreshRegistrationSuggestions()
        => RegistrationSuggestions = FilterSuggestions(Options.Registrations, Registration);

    private void RefreshSectorSuggestions()
        => SectorSuggestions = FilterSuggestions(Options.Sectors, Sector);

    private void RefreshLocalitySuggestions()
    {
        if (!TryParseCatalogCode(Sector, out var sectorCode))
        {
            LocalitySuggestions = [];
            return;
        }

        LocalitySuggestions = FilterSuggestions(
            Options.Localities
                .Where(value => value.SectorCode == sectorCode)
                .Select(value => value.Label)
                .ToList(),
            Locality);
    }

    private void ClearLocalityWhenSectorChanges()
    {
        if (string.IsNullOrWhiteSpace(Locality))
        {
            return;
        }

        if (!TryGetSelectedLocality(out _))
        {
            SelectedLocality = null;
            Locality = string.Empty;
        }
    }

    private bool TryGetSelectedLocality(out PostCallLocalityOption? locality)
    {
        locality = null;
        if (!TryParseCatalogCode(Sector, out var sectorCode) ||
            !TryParseCatalogCode(Locality, out var localityCode))
        {
            return false;
        }

        locality = Options.Localities.FirstOrDefault(value =>
            value.Code == localityCode &&
            value.SectorCode == sectorCode &&
            string.Equals(value.Label, Locality.Trim(), StringComparison.CurrentCultureIgnoreCase));
        return locality is not null;
    }

    private static bool TryParseCatalogCode(string? value, out int code)
    {
        var candidate = value?.Trim() ?? string.Empty;
        var separator = candidate.IndexOf(" - ", StringComparison.Ordinal);
        if (separator >= 0)
        {
            candidate = candidate[..separator];
        }

        return int.TryParse(candidate, out code) && code > 0;
    }

    private static IReadOnlyList<string> FilterSuggestions(
        IReadOnlyList<string> source,
        string? searchText)
    {
        var query = searchText?.Trim() ?? string.Empty;
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return source
            .Where(value => terms.Length == 0 ||
                terms.All(term => value.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(value => SuggestionRank(value, query))
            .ThenBy(value => value, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaximumVisibleSuggestions)
            .ToList();
    }

    private static int SuggestionRank(string value, string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return 0;
        }

        if (value.Equals(query, StringComparison.CurrentCultureIgnoreCase))
        {
            return 0;
        }

        if (value.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
        {
            return 1;
        }

        return value.Contains(query, StringComparison.CurrentCultureIgnoreCase) ? 2 : 3;
    }
}
