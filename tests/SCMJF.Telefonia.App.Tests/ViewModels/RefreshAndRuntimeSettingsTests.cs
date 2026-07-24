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
