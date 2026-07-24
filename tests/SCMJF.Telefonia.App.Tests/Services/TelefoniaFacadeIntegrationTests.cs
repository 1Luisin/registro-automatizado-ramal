using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;
using SCMJF.Telefonia.Infrastructure.Security;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class TelefoniaFacadeIntegrationTests
{
    [Fact]
    public async Task SearchCallsDoesNotDuplicateRowsWhenLegacyContactsShareAnExtension()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var now = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        var call = await fixture.SeedCallAsync("shared-call", 1, CallStatus.Finished, now);
        await fixture.SeedContactAsync("2197", "Nome antigo", now, true);
        await fixture.SeedContactAsync("2197", "Nome atual", now.AddMinutes(1), true);

        var result = await fixture.Facade.SearchCallsAsync(new CallSearchFilter(
            null, null, null, null, null, null, null, false, false, 1, 50), cancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(call.Id, item.Id);
        Assert.Equal("Nome atual", item.Name);
    }

    [Fact]
    public async Task CallDetailsScopesRawTimelineToTheSelectedOccurrence()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var start = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        var first = await fixture.SeedCallAsync("reused-call", 1, CallStatus.Finished, start, start.AddMinutes(5));
        _ = await fixture.SeedCallAsync("reused-call", 2, CallStatus.Finished, start.AddHours(24), start.AddHours(24).AddMinutes(5));
        await fixture.SeedRawEventAsync("reused-call", "FIRST_INCOMING", start);
        await fixture.SeedRawEventAsync("reused-call", "FIRST_ENDED", start.AddMinutes(5));
        await fixture.SeedRawEventAsync("reused-call", "SECOND_INCOMING", start.AddHours(24));
        await fixture.SeedRawEventAsync("reused-call", "SECOND_ENDED", start.AddHours(24).AddMinutes(5));

        var details = await fixture.Facade.GetCallDetailsAsync(first.Id, cancellationToken);

        Assert.NotNull(details);
        Assert.Collection(
            details.Timeline,
            value => Assert.Equal("FIRST_INCOMING", value.Type),
            value => Assert.Equal("FIRST_ENDED", value.Type));
    }

    [Fact]
    public async Task DialingCallCanBeEndedFromTheActiveCallsView()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        _ = await fixture.SeedCallAsync(
            "outgoing-call",
            1,
            CallStatus.Dialing,
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero),
            null,
            CallDirection.Outgoing);

        var item = Assert.Single(await fixture.Facade.GetActiveCallsAsync(cancellationToken));

        Assert.True(item.CanEnd);
        Assert.False(item.CanAnswer);
        Assert.False(item.CanReject);
    }

    [Fact]
    public async Task RecentCommandAuditsOmitCommandValueAndSanitizeErrors()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        await fixture.SeedCommandAuditAsync("token=segredo-absoluto");

        var item = Assert.Single(await fixture.Facade.GetRecentCommandAuditsAsync(cancellationToken));

        Assert.DoesNotContain("segredo-absoluto", item.Error, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", item.Error, StringComparison.Ordinal);
        Assert.Equal("Atender", item.CommandType);
        Assert.Equal("Falhou", item.Result);
        Assert.Null(typeof(CommandAuditItem).GetProperty("CommandValue"));
    }

    private sealed class FacadeFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly TestDbContextFactory _factory;

        private FacadeFixture(
            SqliteConnection connection,
            TestDbContextFactory factory,
            TelefoniaFacade facade,
            Device device)
        {
            _connection = connection;
            _factory = factory;
            Facade = facade;
            Device = device;
        }

        public TelefoniaFacade Facade { get; }
        public Device Device { get; }

        public static async Task<FacadeFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
                .UseSqlite(connection)
                .Options;
            var factory = new TestDbContextFactory(options);
            await using (var db = await factory.CreateDbContextAsync())
            {
                await db.Database.EnsureCreatedAsync();
            }

            var now = new DateTimeOffset(2026, 7, 24, 11, 0, 0, TimeSpan.Zero);
            var device = new Device
            {
                Id = Guid.NewGuid(),
                Name = "Yealink teste",
                MacAddress = "805E0C22913E",
                IpAddress = "172.18.93.168",
                LocalExtension = "STJF-2199",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            await using (var db = await factory.CreateDbContextAsync())
            {
                db.Devices.Add(device);
                await db.SaveChangesAsync();
            }

            var devices = new DeviceRepository(factory);
            var contacts = new ContactRepository(factory);
            var settings = new MemorySettingsStore(new TelefoniaSettings { CorrelationWindowHours = 6 });
            var secrets = new MemorySecretStore();
            var listener = new TestListenerControl();
            var monitor = new RuntimeTelephonyListenerOptionsMonitor(new TelephonyListenerOptions());
            var listenerConfiguration = new ListenerConfigurationCoordinator(monitor, settings, secrets, devices, listener);
            var notifications = new CallNotificationHub(NullLogger<CallNotificationHub>.Instance);
            var facade = new TelefoniaFacade(
                factory,
                devices,
                contacts,
                new YealinkCredentialStore(secrets),
                new UnsupportedCommandService(),
                settings,
                secrets,
                new UnsupportedEventStore(),
                new UnsupportedEventChannel(),
                notifications,
                listener,
                listenerConfiguration,
                TimeProvider.System,
                NullLogger<TelefoniaFacade>.Instance);
            return new FacadeFixture(connection, factory, facade, device);
        }

        public async Task<Call> SeedCallAsync(
            string callId,
            int occurrence,
            CallStatus status,
            DateTimeOffset startedAt,
            DateTimeOffset? terminatedAt = null,
            CallDirection direction = CallDirection.Incoming)
        {
            var call = new Call
            {
                Id = Guid.NewGuid(),
                DeviceId = Device.Id,
                CallId = callId,
                CorrelationOccurrence = occurrence,
                Direction = direction,
                Status = status,
                LocalExtension = Device.LocalExtension,
                RemoteExtension = "2197",
                StartedAtUtc = startedAt,
                LastEventAtUtc = terminatedAt ?? startedAt,
                TerminatedAtUtc = terminatedAt,
                CreatedAtUtc = startedAt,
                UpdatedAtUtc = terminatedAt ?? startedAt
            };
            await using var db = await _factory.CreateDbContextAsync();
            db.Calls.Add(call);
            await db.SaveChangesAsync();
            return call;
        }

        public async Task SeedContactAsync(string extension, string name, DateTimeOffset updatedAt, bool isActive)
        {
            await using var db = await _factory.CreateDbContextAsync();
            db.Contacts.Add(new Contact
            {
                Id = Guid.NewGuid(),
                Extension = extension,
                Name = name,
                IsActive = isActive,
                CreatedAtUtc = updatedAt,
                UpdatedAtUtc = updatedAt
            });
            await db.SaveChangesAsync();
        }

        public async Task SeedRawEventAsync(string callId, string eventName, DateTimeOffset receivedAt)
        {
            await using var db = await _factory.CreateDbContextAsync();
            db.RawEvents.Add(new RawEvent
            {
                Id = Guid.NewGuid(),
                DeviceId = Device.Id,
                CallId = callId,
                RawEventName = eventName,
                QueryString = string.Empty,
                ParametersJson = "{}",
                ReceivedAtUtc = receivedAt
            });
            await db.SaveChangesAsync();
        }

        public async Task SeedCommandAuditAsync(string error)
        {
            var requestedAt = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
            await using var db = await _factory.CreateDbContextAsync();
            db.CommandAudits.Add(new CommandAudit
            {
                Id = Guid.NewGuid(),
                DeviceId = Device.Id,
                CommandType = YealinkCommandType.Answer,
                CommandValue = "OK",
                RequestedAtUtc = requestedAt,
                CompletedAtUtc = requestedAt.AddSeconds(1),
                Result = "Failed",
                ErrorMessageSanitized = error
            });
            await db.SaveChangesAsync();
        }

        public async ValueTask DisposeAsync()
        {
            Facade.Dispose();
            await _connection.DisposeAsync();
        }
    }

    private sealed class TestDbContextFactory(DbContextOptions<TelefoniaDbContext> options)
        : IDbContextFactory<TelefoniaDbContext>
    {
        public TelefoniaDbContext CreateDbContext() => new(options);

        public Task<TelefoniaDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateDbContext());
        }
    }

    private sealed class MemorySettingsStore(TelefoniaSettings settings) : ISettingsStore
    {
        public TelefoniaSettings Current { get; private set; } = settings;
        public Task<TelefoniaSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);
        public Task SaveAsync(TelefoniaSettings value, CancellationToken cancellationToken = default)
        {
            Current = value;
            return Task.CompletedTask;
        }
    }

    private sealed class MemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
        public Task SaveAsync(string key, string secret, CancellationToken cancellationToken = default)
        {
            _values[key] = secret;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_values.GetValueOrDefault(key));

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_values.ContainsKey(key));

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _values.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class TestListenerControl : ITelephonyListenerControl
    {
        public bool IsRunning => false;
        public string? LastError => null;
        public Task StartListenerAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopListenerAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class UnsupportedCommandService : IYealinkCommandService
    {
        public Task<YealinkCommandResult> SendAsync(
            YealinkCommandRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class UnsupportedEventStore : IIncomingEventStore
    {
        public ValueTask SaveReceivedAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public ValueTask MarkProcessedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public ValueTask MarkFailedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, string failureCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class UnsupportedEventChannel : IIncomingEventChannel
    {
        public ValueTask EnqueueAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public IAsyncEnumerable<IncomingTelephonyEvent> ReadAllAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
