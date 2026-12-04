using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class PostCallFormViewModelTests
{
    [Fact]
    public async Task RemoteAttendanceRequiresNumericDotsCodeAndPersistsAllFields()
    {
        PostCallRecordInput? saved = null;
        var facade = new FakeTelefoniaFacade
        {
            SavePostCallRecordHandler = (input, _) =>
            {
                saved = input;
                return Task.CompletedTask;
            }
        };
        var closed = false;
        var viewModel = CreateViewModel(facade, () => closed = true);
        viewModel.Registration = " 19033 ";
        viewModel.Sector = " Tecnologia ";
        viewModel.AttendanceType = AttendanceTypeOptions.Vnc;
        viewModel.IpOrCode = "172.18.2.6";
        viewModel.Report = "Sem acesso ao sistema";
        viewModel.Service = "Acesso remoto";
        viewModel.PerformedService = "Cache limpo e acesso validado";

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.NotNull(saved);
        Assert.Equal(AttendanceTypeOptions.Vnc, saved.AttendanceType);
        Assert.Equal("172.18.2.6", saved.IpOrCode);
        Assert.Equal("Sem acesso ao sistema", saved.Report);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task RemoteAttendanceDoesNotSaveInvalidCode()
    {
        var called = false;
        var facade = new FakeTelefoniaFacade
        {
            SavePostCallRecordHandler = (_, _) =>
            {
                called = true;
                return Task.CompletedTask;
            }
        };
        var viewModel = CreateViewModel(facade, () => { });
        viewModel.Registration = "19033";
        viewModel.Sector = "Tecnologia";
        viewModel.AttendanceType = AttendanceTypeOptions.AnyDesk;
        viewModel.IpOrCode = "123-456";
        viewModel.Report = "Relato";
        viewModel.Service = "Serviço";
        viewModel.PerformedService = "Realizado";

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.False(called);
        Assert.Equal("IP/CÓDIGO aceita somente números e pontos.", viewModel.ErrorMessage);
    }

    [Fact]
    public void VoiceOnlyHidesAndClearsRemoteCode()
    {
        var viewModel = CreateViewModel(new FakeTelefoniaFacade(), () => { });
        viewModel.AttendanceType = AttendanceTypeOptions.Vnc;
        viewModel.IpOrCode = "123.456";

        viewModel.AttendanceType = AttendanceTypeOptions.VoiceOnly;

        Assert.False(viewModel.IsRemoteAssistance);
        Assert.Empty(viewModel.IpOrCode);
    }

    [Fact]
    public void CatalogSelectionIsCopiedToVisibleFormFields()
    {
        var viewModel = CreateViewModel(
            new FakeTelefoniaFacade(),
            () => { },
            new PostCallFormOptions(
                ["M046328 - DAVID CORREIA GOMES"],
                ["12 - TECNOLOGIA DA INFORMACAO"],
                ["479 - TI - ATENDIMENTO TELEFONICO"]));

        viewModel.SelectedRegistration = "M046328 - DAVID CORREIA GOMES";
        viewModel.SelectedSector = "12 - TECNOLOGIA DA INFORMACAO";
        viewModel.SelectedService = "479 - TI - ATENDIMENTO TELEFONICO";

        Assert.Equal(viewModel.SelectedRegistration, viewModel.Registration);
        Assert.Equal(viewModel.SelectedSector, viewModel.Sector);
        Assert.Equal(viewModel.SelectedService, viewModel.Service);
    }

    [Fact]
    public void LargeRegistrationCatalogFiltersAllValuesWithoutRenderingEveryItem()
    {
        var registrations = Enumerable.Range(1, 5000)
            .Select(value => $"M{value:D6} - PESSOA {value:D4}")
            .ToList();
        var viewModel = CreateViewModel(
            new FakeTelefoniaFacade(),
            () => { },
            new PostCallFormOptions(registrations, [], []));

        Assert.Equal(5000, viewModel.Options.Registrations.Count);
        Assert.Equal(80, viewModel.RegistrationSuggestions.Count);

        viewModel.Registration = "PESSOA 4321";

        Assert.Equal(["M004321 - PESSOA 4321"], viewModel.RegistrationSuggestions);
        Assert.Equal(5000, viewModel.Options.Registrations.Count);
    }

    private static PostCallFormViewModel CreateViewModel(
        ITelefoniaFacade facade,
        Action close,
        PostCallFormOptions? options = null) => new(
        new PostCallContext(
            Guid.NewGuid(),
            "Arthur",
            "2197",
            "STJF-2199",
            "Yealink",
            "Recebida",
            new DateTime(2026, 12, 3, 10, 0, 0),
            new DateTime(2026, 12, 3, 10, 5, 0)),
        options ?? new PostCallFormOptions([], [], []),
        facade,
        close);
}
