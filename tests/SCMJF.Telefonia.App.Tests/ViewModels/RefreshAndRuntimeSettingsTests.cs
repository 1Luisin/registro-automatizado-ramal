using System.IO;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Maintenance;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class RefreshAndRuntimeSettingsTests
{
    [Fact]
    public async Task SavingDeviceReloadsListAndSelectsPersistedDevice()
    {
        var saved = TestModels.Device();
        var facade = new FakeTelefoniaFacade();
        facade.SaveDeviceHandler = (device, _) =>
        {
            facade.Devices = [saved];
            return Task.FromResult(saved);
        };
        var viewModel = new DevicesViewModel(facade)
        {
            Name = saved.Name,
            MacAddress = saved.MacAddress,
            IpAddress = saved.IpAddress,
            LocalExtension = saved.LocalExtension,
            AllowedSourceIp = saved.AllowedSourceIp
        };

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, facade.GetDevicesCallCount);
        Assert.Same(saved, viewModel.SelectedDevice);
        Assert.Single(viewModel.Devices);
    }

    [Fact]
    public async Task SavingContactReloadsListAndSelectsPersistedContact()
    {
        var saved = new ContactItem(
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            "2199",
            "Maria",
            "Recepção",
            null,
            true);
        var facade = new FakeTelefoniaFacade();
        facade.SaveContactHandler = (contact, _) =>
        {
            facade.Contacts = [saved];
            return Task.FromResult(saved);
        };
        var viewModel = new ContactsViewModel(facade)
        {
            Extension = saved.Extension,
            Name = saved.Name
        };

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, facade.SearchContactsCallCount);
        Assert.Same(saved, viewModel.SelectedContact);
        Assert.Single(viewModel.Contacts);
    }

    [Fact]
    public async Task DeviceLiveRefreshUpdatesListWithoutOverwritingUnsavedEditorFields()
    {
        var original = TestModels.Device();
        var refreshed = original with
        {
            Name = "Recepção atualizada no banco",
            IpAddress = "172.18.93.200",
            Firmware = "44.84.0.200",
            RegistrationStatus = "Desconectado",
            IsOnline = false
        };
        var facade = new FakeTelefoniaFacade
        {
            Devices = [original]
        };
        var viewModel = new DevicesViewModel(facade);

        await viewModel.RefreshAsync(TestContext.Current.CancellationToken);
        viewModel.Name = "Nome ainda não salvo";
        viewModel.IpAddress = "172.18.93.250";
        viewModel.Firmware = "firmware em edição";

        facade.Devices = [refreshed];
        await viewModel.RefreshLiveAsync(TestContext.Current.CancellationToken);

        Assert.Same(refreshed, Assert.Single(viewModel.Devices));
        Assert.Same(refreshed, viewModel.SelectedDevice);
        Assert.Equal("Nome ainda não salvo", viewModel.Name);
        Assert.Equal("172.18.93.250", viewModel.IpAddress);
        Assert.Equal("firmware em edição", viewModel.Firmware);
        Assert.Equal(2, facade.GetDevicesCallCount);
    }

    [Fact]
    public async Task ContactLiveRefreshUpdatesListWithoutOverwritingUnsavedEditorFields()
    {
        var original = new ContactItem(
            Guid.Parse("88888888-8888-8888-8888-888888888888"),
            "2199",
            "Maria",
            "Recepção",
            "Contato original",
            true);
        var refreshed = original with
        {
            Extension = "2200",
            Name = "Maria atualizada no banco",
            Department = "Administrativo",
            Notes = "Alterado externamente",
            IsActive = false
        };
        var facade = new FakeTelefoniaFacade
        {
            Contacts = [original]
        };
        var viewModel = new ContactsViewModel(facade);

        await viewModel.RefreshAsync(TestContext.Current.CancellationToken);
        viewModel.Extension = "ramal em edição";
        viewModel.Name = "Nome ainda não salvo";
        viewModel.Department = "Setor em edição";
        viewModel.Notes = "Observação em edição";
        viewModel.IsActive = true;

        facade.Contacts = [refreshed];
        await viewModel.RefreshLiveAsync(TestContext.Current.CancellationToken);

        Assert.Same(refreshed, Assert.Single(viewModel.Contacts));
        Assert.Same(refreshed, viewModel.SelectedContact);
        Assert.Equal("ramal em edição", viewModel.Extension);
        Assert.Equal("Nome ainda não salvo", viewModel.Name);
        Assert.Equal("Setor em edição", viewModel.Department);
        Assert.Equal("Observação em edição", viewModel.Notes);
        Assert.True(viewModel.IsActive);
        Assert.Equal(2, facade.SearchContactsCallCount);
    }

    [Fact]
    public async Task HistoryLiveRefreshUpdatesDevicesAndPreservesSelectedDeviceById()
    {
        var original = TestModels.Device();
        var refreshed = original with
        {
            Name = "Recepção atualizada",
            IsOnline = false
        };
        var second = original with
        {
            Id = Guid.Parse("99999999-9999-9999-9999-999999999999"),
            Name = "Administrativo",
            MacAddress = "805E0C229999",
            IpAddress = "172.18.93.169",
            LocalExtension = "2200",
            AllowedSourceIp = "172.18.93.169"
        };
        var facade = new FakeTelefoniaFacade
        {
            Devices = [original]
        };
        var viewModel = new HistoryViewModel(facade);

        await viewModel.RefreshAsync(TestContext.Current.CancellationToken);
        viewModel.SelectedDevice = Assert.Single(viewModel.Devices);

        facade.Devices = [refreshed, second];
        await viewModel.RefreshLiveAsync(TestContext.Current.CancellationToken);

        Assert.Collection(
            viewModel.Devices,
            first => Assert.Same(refreshed, first),
            secondItem => Assert.Same(second, secondItem));
        Assert.Same(refreshed, viewModel.SelectedDevice);
        Assert.Equal(original.Id, facade.LastSearchFilter?.DeviceId);
        Assert.Equal(2, facade.GetDevicesCallCount);
    }

    [Fact]
    public async Task SimulationReloadsEventsAndDisplaysSanitizedListenerError()
    {
        var rawEvent = new RawEventItem(
            Guid.Parse("55555555-5555-5555-5555-555555555555"),
            DateTime.Now,
            "INCOMING",
            "call-1",
            "172.18.93.168",
            "Processado",
            null);
        var facade = new FakeTelefoniaFacade();
        var commandAudit = new CommandAuditItem(
            Guid.Parse("66666666-6666-6666-6666-666666666666"),
            DateTime.Now,
            DateTime.Now,
            Guid.Parse("77777777-7777-7777-7777-777777777777"),
            "Yealink",
            null,
            "Answer",
            200,
            "Sent",
            null);
        facade.CommandAudits = [commandAudit];
        facade.SimulationHandler = (_, _) =>
        {
            facade.RawEvents = [rawEvent];
            return Task.CompletedTask;
        };
        var listener = new FakeListenerControl
        {
            LastError = "Falha token=segredo ao abrir a porta"
        };
        var viewModel = new DiagnosticsViewModel(
            facade,
            new ApplicationPaths(Path.GetTempPath()),
            new FakeSettingsStore(),
            new FakeMaintenanceService(),
            new FakeDiagnosticPackageService(),
            listener);

        await viewModel.SimulateCommand.ExecuteAsync("INCOMING");

        Assert.Same(rawEvent, Assert.Single(viewModel.RawEvents));
        Assert.Same(commandAudit, Assert.Single(viewModel.CommandAudits));
        Assert.Contains("Parado:", viewModel.ListenerStatus, StringComparison.Ordinal);
        Assert.DoesNotContain("segredo", viewModel.ListenerStatus, StringComparison.Ordinal);
    }

    private sealed class FakeListenerControl : ITelephonyListenerControl
    {
        public bool IsRunning { get; init; }
        public string? LastError { get; init; }
        public Task StartListenerAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopListenerAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeSettingsStore : ISettingsStore
    {
        public TelefoniaSettings Current { get; private set; } = new();
        public Task<TelefoniaSettings> LoadAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Current);

        public Task SaveAsync(TelefoniaSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMaintenanceService : IDatabaseMaintenanceService
    {
        public Task<string> CreateBackupAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(string.Empty);

        public Task<IntegrityCheckResult> CheckIntegrityAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new IntegrityCheckResult(true, "ok"));

        public Task PrepareRestoreAsync(string backupPath, bool confirmed, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<bool> ApplyPendingRestoreAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<int> ApplyRetentionAsync(int retentionDays, CancellationToken cancellationToken = default)
            => Task.FromResult(0);
    }

    private sealed class FakeDiagnosticPackageService : IDiagnosticPackageService
    {
        public Task<string> CreateAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(string.Empty);
    }
}

[CollectionDefinition("Duration display", DisableParallelization = true)]
public sealed class DurationDisplayTestGroup;

[Collection("Duration display")]
public sealed class DurationDisplayTests
{
    [Fact]
    public void FormatUsesConfiguredModeAndClampsNegativeValues()
    {
        var previousMode = DurationDisplay.FormatMode;
        try
        {
            DurationDisplay.FormatMode = "compacto";
            Assert.Equal("2h 3min 4s", DurationDisplay.Format(new TimeSpan(2, 3, 4)));
            Assert.Equal("0s", DurationDisplay.Format(TimeSpan.FromSeconds(-1)));

            DurationDisplay.FormatMode = "hh:mm:ss";
            Assert.Equal("02:03:04", DurationDisplay.Format(new TimeSpan(2, 3, 4)));
        }
        finally
        {
            DurationDisplay.FormatMode = previousMode;
        }
    }
}
