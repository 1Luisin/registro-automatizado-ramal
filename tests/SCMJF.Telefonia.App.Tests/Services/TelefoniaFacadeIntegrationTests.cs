using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Utilities;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;
using SCMJF.Telefonia.Infrastructure.Oracle;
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
    public async Task DashboardExcludesSimulationsFromEveryCallMetricAndFiltersThemBeforeRecentLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var now = new DateTimeOffset(2026, 7, 24, 15, 0, 0, TimeSpan.Zero);
        var realIncoming = await fixture.SeedCallAsync(
            "real-incoming",
            1,
            CallStatus.Finished,
            now.AddMinutes(-40),
            now.AddMinutes(-35),
            CallDirection.Incoming,
            now.AddMinutes(-39),
            12);
        var realOutgoing = await fixture.SeedCallAsync(
            "real-outgoing",
            1,
            CallStatus.Finished,
            now.AddMinutes(-30),
            now.AddMinutes(-25),
            CallDirection.Outgoing);
        var realMissed = await fixture.SeedCallAsync(
            "real-missed",
            1,
            CallStatus.Missed,
            now.AddMinutes(-20),
            now.AddMinutes(-19));
        var realActive = await fixture.SeedCallAsync(
            "real-active",
            1,
            CallStatus.InProgress,
            now.AddMinutes(-10),
            direction: CallDirection.Outgoing);

        for (var index = 0; index < 13; index++)
        {
            await fixture.SeedCallAsync(
                $"{SimulationCallIds.Prefix}dashboard-{index}",
                1,
                index % 2 == 0 ? CallStatus.InProgress : CallStatus.Missed,
                now.AddMinutes(index + 1),
                direction: index % 2 == 0 ? CallDirection.Incoming : CallDirection.Outgoing,
                establishedAt: now.AddMinutes(index + 1).AddSeconds(1),
                ringDurationSeconds: 999);
        }

        var dashboard = await fixture.Facade.GetDashboardAsync(cancellationToken);

        Assert.Equal(1, dashboard.ActiveCalls);
        Assert.Equal(2, dashboard.IncomingToday);
        Assert.Equal(2, dashboard.OutgoingToday);
        Assert.Equal(1, dashboard.MissedToday);
        Assert.Equal(TimeSpan.FromSeconds(12), dashboard.AverageAnswerTime);
        Assert.Equal(
            [realActive.Id, realMissed.Id, realOutgoing.Id, realIncoming.Id],
            dashboard.RecentCalls.Select(call => call.Id));
    }

    [Theory]
    [InlineData("ANSWER", "ESTABLISHED")]
    [InlineData("REJECT", "REJECTED")]
    [InlineData("END", "TERMINATED")]
    [InlineData("HOLD", "HOLD")]
    [InlineData("UNHOLD", "UNHOLD")]
    public async Task SimulationCallCommandsPublishSyntheticEventsWithoutUsingPhysicalService(
        string command,
        string expectedEvent)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var call = await fixture.SeedCallAsync(
            "SIM-persisted-call",
            1,
            command switch
            {
                "END" or "HOLD" => CallStatus.InProgress,
                "UNHOLD" => CallStatus.OnHold,
                _ => CallStatus.Ringing
            },
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        var result = await fixture.Facade.SendCommandAsync(
            fixture.Device.Id,
            call.Id,
            command,
            cancellationToken: cancellationToken);

        Assert.True(result.Succeeded);
        Assert.Empty(fixture.CommandService.Requests);
        var saved = Assert.Single(fixture.EventStore.SavedEvents);
        var queued = Assert.Single(fixture.EventChannel.EnqueuedEvents);
        Assert.Same(saved, queued);
        Assert.Equal(expectedEvent, saved.EventName);
        Assert.Equal(expectedEvent, saved.RawEventName);
        Assert.Equal(call.CallId, saved.CallId);
        Assert.Equal(expectedEvent, Assert.Single(saved.Parameters["evento"]));
    }

    [Theory]
    [InlineData("ANSWER", YealinkCommandType.Answer, "ANSWER")]
    [InlineData("REJECT", YealinkCommandType.Reject, "CANCEL")]
    [InlineData("END", YealinkCommandType.End, "CALLEND")]
    [InlineData("HOLD", YealinkCommandType.Hold, "TEST-HOLD")]
    [InlineData("UNHOLD", YealinkCommandType.Resume, "TEST-RESUME")]
    public async Task RealCallCommandsContinueUsingPhysicalService(
        string command,
        YealinkCommandType expectedCommandType,
        string expectedCommandValue)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var call = await fixture.SeedCallAsync(
            "real-call",
            1,
            command == "UNHOLD" ? CallStatus.OnHold : CallStatus.InProgress,
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        var result = await fixture.Facade.SendCommandAsync(
            fixture.Device.Id,
            call.Id,
            command,
            cancellationToken: cancellationToken);

        Assert.True(result.Succeeded);
        var request = Assert.Single(fixture.CommandService.Requests);
        Assert.Equal(fixture.Device.Id, request.DeviceId);
        Assert.Equal(call.Id, request.CallId);
        Assert.Equal(expectedCommandType, request.CommandType);
        Assert.Equal(expectedCommandValue, request.CommandValue);
        Assert.Empty(fixture.EventStore.SavedEvents);
        Assert.Empty(fixture.EventChannel.EnqueuedEvents);
    }

    [Fact]
    public async Task DirectTransferSendsF1DestinationAndF1InOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var call = await fixture.SeedCallAsync(
            "real-transfer-call",
            1,
            CallStatus.InProgress,
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        var result = await fixture.Facade.TransferDirectAsync(
            fixture.Device.Id,
            call.Id,
            "2863",
            cancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["F1", "2", "8", "6", "3", "F1"],
            fixture.CommandService.Requests.Select(request => request.CommandValue));
        Assert.All(fixture.CommandService.Requests, request =>
        {
            Assert.Equal(fixture.Device.Id, request.DeviceId);
            Assert.Equal(call.Id, request.CallId);
            Assert.Equal(YealinkCommandType.DirectTransfer, request.CommandType);
        });
    }

    [Theory]
    [InlineData("SIM-transfer-call", "2863", "chamada real")]
    [InlineData("real-transfer-call", "28A3", "1 a 32 números")]
    public async Task DirectTransferRejectsUnsupportedCallOrDestination(
        string physicalCallId,
        string destination,
        string expectedMessage)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var call = await fixture.SeedCallAsync(
            physicalCallId,
            1,
            CallStatus.InProgress,
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        var result = await fixture.Facade.TransferDirectAsync(
            fixture.Device.Id,
            call.Id,
            destination,
            cancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(expectedMessage, result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(fixture.CommandService.Requests);
    }

    [Fact]
    public async Task NewIncomingSimulationTerminatesPersistedSimulationBeforeCreatingAnother()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var previous = await fixture.SeedCallAsync(
            "SIM-previous-call",
            1,
            CallStatus.Ringing,
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        await fixture.Facade.SimulateAsync("INCOMING", cancellationToken);

        Assert.Collection(
            fixture.EventStore.SavedEvents,
            terminated =>
            {
                Assert.Equal("TERMINATED", terminated.EventName);
                Assert.Equal(previous.CallId, terminated.CallId);
            },
            incoming =>
            {
                Assert.Equal("INCOMING", incoming.EventName);
                Assert.StartsWith("SIM-", incoming.CallId, StringComparison.Ordinal);
                Assert.NotEqual(previous.CallId, incoming.CallId);
            });
        Assert.Equal(
            fixture.EventStore.SavedEvents.Select(value => (value.EventName, value.CallId)),
            fixture.EventChannel.EnqueuedEvents.Select(value => (value.EventName, value.CallId)));
        Assert.Empty(fixture.CommandService.Requests);
    }

    [Fact]
    public async Task VisualNotificationsArePublishedInCallOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var startedAt = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        var persisted = await fixture.SeedCallAsync("ordered-call", 1, CallStatus.Ringing, startedAt);
        var observed = new List<string>();
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Facade.IncomingCall += (_, _) => observed.Add("incoming");
        fixture.Facade.ActiveCallChanged += (_, _) => observed.Add("changed");
        fixture.Facade.CallEnded += (_, _) =>
        {
            observed.Add("ended");
            completed.TrySetResult(true);
        };

        await fixture.Notifications.PublishAsync(new CallNotification(
            CallNotificationKind.Incoming,
            Snapshot(persisted, CallStatus.Ringing)));
        await fixture.Notifications.PublishAsync(new CallNotification(
            CallNotificationKind.Updated,
            Snapshot(persisted, CallStatus.InProgress)));
        await fixture.Notifications.PublishAsync(new CallNotification(
            CallNotificationKind.Ended,
            Snapshot(persisted, CallStatus.Finished)));

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        Assert.Equal(["incoming", "changed", "ended"], observed);

        static Call Snapshot(Call source, CallStatus status) => new()
        {
            Id = source.Id,
            DeviceId = source.DeviceId,
            CallId = source.CallId,
            CorrelationOccurrence = source.CorrelationOccurrence,
            Direction = source.Direction,
            Status = status,
            LocalExtension = source.LocalExtension,
            RemoteExtension = source.RemoteExtension,
            StartedAtUtc = source.StartedAtUtc,
            EstablishedAtUtc = status == CallStatus.Ringing ? null : source.StartedAtUtc,
            LastEventAtUtc = source.LastEventAtUtc,
            TerminatedAtUtc = status == CallStatus.Finished ? source.LastEventAtUtc : null,
            CreatedAtUtc = source.CreatedAtUtc,
            UpdatedAtUtc = source.UpdatedAtUtc
        };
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

    [Fact]
    public async Task PostCallRecordIsPersistedAndFeedsFutureSelectors()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var startedAt = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        var call = await fixture.SeedCallAsync(
            "real-post-call",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(8),
            establishedAt: startedAt.AddSeconds(4));

        await fixture.Facade.SavePostCallRecordAsync(new PostCallRecordInput(
            call.Id,
            "19033",
            "12 - Tecnologia da Informação",
            AttendanceTypeOptions.AnyDesk,
            "987.654.321",
            "Usuário sem acesso ao sistema",
            "408 - ANTIGA SALA DA TECNOLOGIA",
            "Credenciais revisadas e acesso restabelecido"), cancellationToken);

        var saved = await fixture.GetPostCallRecordAsync(call.Id);
        Assert.NotNull(saved);
        Assert.Equal("19033", saved.Registration);
        Assert.Equal("408 - ANTIGA SALA DA TECNOLOGIA", saved.Locality);
        Assert.Equal(OracleTelephoneServiceOrderRules.OrderTypeLabel, saved.Service);
        Assert.Equal(AttendanceTypeOptions.AnyDesk, saved.AttendanceType);
        Assert.Equal("987.654.321", saved.IpOrCode);
        var options = await fixture.Facade.GetPostCallFormOptionsAsync(cancellationToken);
        Assert.Contains("19033", options.Registrations);
        Assert.Contains("12 - Tecnologia da Informação", options.Sectors);
        Assert.Contains(options.Localities, value => value.Code == 408 && value.SectorCode == 12);
        Assert.Equal(OracleServiceOrderSyncStatuses.NotRequested, saved.OracleSyncStatus);
    }

    [Fact]
    public async Task PostCallRecordRequestsImmediateOracleSynchronizationWhenEnabled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var synchronizer = new RecordingOracleServiceOrderSynchronizer
        {
            Result = new OracleServiceOrderSyncResult(OracleServiceOrderSyncStatuses.Pending)
        };
        await using var fixture = await FacadeFixture.CreateAsync(
            new TelefoniaSettings
            {
                CorrelationWindowHours = 6,
                OracleCatalogEnabled = true,
                OracleServiceOrderWriteEnabled = true,
                OracleDefaultOfficeId = 29,
                OraclePasswordConfigured = true
            },
            oraclePassword: "senha-protegida",
            oracleServiceOrderSynchronizer: synchronizer);
        var startedAt = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        var call = await fixture.SeedCallAsync(
            "real-oracle-sync",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(5));

        await fixture.Facade.SavePostCallRecordAsync(new PostCallRecordInput(
            call.Id,
            "F19033 - LUIS TESTE",
            "12 - TECNOLOGIA DA INFORMACAO",
            AttendanceTypeOptions.VoiceOnly,
            null,
            "Solicitação recebida por telefone",
            "408 - ANTIGA SALA DA TECNOLOGIA",
            "Orientação concluída"), cancellationToken);

        var saved = await fixture.GetPostCallRecordAsync(call.Id);
        Assert.NotNull(saved);
        Assert.Equal(OracleServiceOrderSyncStatuses.Pending, saved.OracleSyncStatus);
        Assert.Equal($"SCMJF:{call.Id:N}", saved.OracleIntegrationKey);
        Assert.Equal(saved.Id, synchronizer.RecordId);
        Assert.Equal(1, synchronizer.CallCount);
    }

    [Fact]
    public async Task PostCallSelectorsMergeReadOnlyOracleCatalogsWithLocalHistory()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var oracle = new RecordingOracleCatalogReader
        {
            Result = new OracleCatalogSnapshot(
                ["19033 - LUIS TESTE"],
                ["12 - TECNOLOGIA DA INFORMACAO"],
                [
                    new OracleLocalityOption(408, "ANTIGA SALA DA TECNOLOGIA", 12),
                    new OracleLocalityOption(409, "SALA DE SUPORTE", 12)
                ])
        };
        await using var fixture = await FacadeFixture.CreateAsync(
            new TelefoniaSettings
            {
                CorrelationWindowHours = 6,
                OracleCatalogEnabled = true,
                OracleDataSource = "bd01:1521/prd",
                OracleUserId = "DBAMV",
                OraclePasswordConfigured = true
            },
            oracle,
            "senha-protegida");

        var startedAt = new DateTimeOffset(2026, 12, 7, 14, 0, 0, TimeSpan.Zero);
        var legacyCall = await fixture.SeedCallAsync(
            "legacy-service-not-in-current-catalog",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(2));
        await fixture.Facade.SavePostCallRecordAsync(new PostCallRecordInput(
            legacyCall.Id,
            "19033 - LUIS TESTE",
            "12 - TECNOLOGIA DA INFORMACAO",
            AttendanceTypeOptions.VoiceOnly,
            null,
            "Relato anterior",
            "408 - ANTIGA SALA DA TECNOLOGIA",
            "Atendimento anterior"), cancellationToken);

        var options = await fixture.Facade.GetPostCallFormOptionsAsync(cancellationToken);

        Assert.Contains("19033 - LUIS TESTE", options.Registrations);
        Assert.Contains("12 - TECNOLOGIA DA INFORMACAO", options.Sectors);
        Assert.Contains(options.Localities, value => value.Code == 408 && value.SectorCode == 12);
        Assert.Contains(options.Localities, value => value.Code == 409 && value.SectorCode == 12);
        Assert.Null(options.CatalogNotice);
        Assert.Equal(1, oracle.CallCount);
        Assert.Equal("bd01:1521/prd", oracle.DataSource);
        Assert.Equal("DBAMV", oracle.UserId);
        Assert.Null(oracle.OfficeCode);
    }

    [Fact]
    public async Task PostCallSelectorsPreserveLocalityAndSectorRelationshipsFromLocalHistory()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var startedAt = new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero);
        var tiCall = await fixture.SeedCallAsync(
            "technology-locality-history",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(2));
        var maintenanceCall = await fixture.SeedCallAsync(
            "administration-locality-history",
            1,
            CallStatus.Finished,
            startedAt.AddMinutes(3),
            startedAt.AddMinutes(5));
        await fixture.Facade.SavePostCallRecordAsync(new PostCallRecordInput(
            tiCall.Id,
            "F19033 - LUIS TESTE",
            "12 - TECNOLOGIA DA INFORMACAO",
            AttendanceTypeOptions.VoiceOnly,
            null,
            "Relato TI",
            "408 - ANTIGA SALA DA TECNOLOGIA",
            "Atendimento realizado"), cancellationToken);
        await fixture.Facade.SavePostCallRecordAsync(new PostCallRecordInput(
            maintenanceCall.Id,
            "F19033 - LUIS TESTE",
            "1 - ADMINISTRACAO",
            AttendanceTypeOptions.VoiceOnly,
            null,
            "Relato manutenção",
            "15 - RECEPCAO ADMINISTRATIVA",
            "Atendimento realizado"), cancellationToken);

        var options = await fixture.Facade.GetPostCallFormOptionsAsync(cancellationToken);

        Assert.Contains(options.Localities, value => value.Code == 408 && value.SectorCode == 12);
        Assert.Contains(options.Localities, value => value.Code == 15 && value.SectorCode == 1);
    }

    [Fact]
    public async Task CompletedRealCallRequestsPostCallFormButSimulationDoesNot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await FacadeFixture.CreateAsync();
        var startedAt = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        var realCall = await fixture.SeedCallAsync(
            "real-completed",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(5),
            establishedAt: startedAt.AddSeconds(3));
        var simulation = await fixture.SeedCallAsync(
            $"{SimulationCallIds.Prefix}completed",
            1,
            CallStatus.Finished,
            startedAt,
            startedAt.AddMinutes(2),
            establishedAt: startedAt.AddSeconds(2));
        var observed = new List<Guid>();
        var postCallReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var markerProcessed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Facade.PostCallRequired += (_, context) =>
        {
            observed.Add(context.CallId);
            postCallReceived.TrySetResult(true);
        };
        fixture.Facade.ActiveCallChanged += (_, item) =>
        {
            if (item.Id == simulation.Id)
            {
                markerProcessed.TrySetResult(true);
            }
        };

        await fixture.Notifications.PublishAsync(new CallNotification(CallNotificationKind.Ended, realCall));
        await postCallReceived.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await fixture.Notifications.PublishAsync(new CallNotification(CallNotificationKind.Ended, simulation));
        await fixture.Notifications.PublishAsync(new CallNotification(CallNotificationKind.Updated, simulation));
        await markerProcessed.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        Assert.Equal([realCall.Id], observed);
    }

    private sealed class FacadeFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly TestDbContextFactory _factory;

        private FacadeFixture(
            SqliteConnection connection,
            TestDbContextFactory factory,
            TelefoniaFacade facade,
            Device device,
            RecordingCommandService commandService,
            RecordingEventStore eventStore,
            RecordingEventChannel eventChannel,
            CallNotificationHub notifications,
            RecordingOracleServiceOrderSynchronizer oracleServiceOrderSynchronizer)
        {
            _connection = connection;
            _factory = factory;
            Facade = facade;
            Device = device;
            CommandService = commandService;
            EventStore = eventStore;
            EventChannel = eventChannel;
            Notifications = notifications;
            OracleServiceOrderSynchronizer = oracleServiceOrderSynchronizer;
        }

        public TelefoniaFacade Facade { get; }
        public Device Device { get; }
        public RecordingCommandService CommandService { get; }
        public RecordingEventStore EventStore { get; }
        public RecordingEventChannel EventChannel { get; }
        public CallNotificationHub Notifications { get; }
        public RecordingOracleServiceOrderSynchronizer OracleServiceOrderSynchronizer { get; }

        public static async Task<FacadeFixture> CreateAsync(
            TelefoniaSettings? initialSettings = null,
            IOracleCatalogReader? oracleCatalogReader = null,
            string? oraclePassword = null,
            RecordingOracleServiceOrderSynchronizer? oracleServiceOrderSynchronizer = null)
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
                HoldCommand = "TEST-HOLD",
                ResumeCommand = "TEST-RESUME",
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
            var settings = new MemorySettingsStore(
                initialSettings ?? new TelefoniaSettings { CorrelationWindowHours = 6 });
            var secrets = new MemorySecretStore();
            if (!string.IsNullOrWhiteSpace(oraclePassword))
            {
                await secrets.SaveAsync(OracleCatalogCredentials.PasswordSecretKey, oraclePassword);
            }
            var listener = new TestListenerControl();
            var monitor = new RuntimeTelephonyListenerOptionsMonitor(new TelephonyListenerOptions());
            var listenerConfiguration = new ListenerConfigurationCoordinator(monitor, settings, secrets, devices, listener);
            var notifications = new CallNotificationHub(NullLogger<CallNotificationHub>.Instance);
            var commandService = new RecordingCommandService();
            var eventStore = new RecordingEventStore();
            var eventChannel = new RecordingEventChannel();
            var serviceOrderSynchronizer = oracleServiceOrderSynchronizer ?? new RecordingOracleServiceOrderSynchronizer();
            var facade = new TelefoniaFacade(
                factory,
                devices,
                contacts,
                new YealinkCredentialStore(secrets),
                commandService,
                settings,
                secrets,
                eventStore,
                eventChannel,
                notifications,
                listener,
                listenerConfiguration,
                oracleCatalogReader ?? new OracleCatalogReader(),
                serviceOrderSynchronizer,
                new FixedTimeProvider(new DateTimeOffset(2026, 7, 24, 15, 0, 0, TimeSpan.Zero)),
                NullLogger<TelefoniaFacade>.Instance);
            return new FacadeFixture(
                connection,
                factory,
                facade,
                device,
                commandService,
                eventStore,
                eventChannel,
                notifications,
                serviceOrderSynchronizer);
        }

        public async Task<Call> SeedCallAsync(
            string callId,
            int occurrence,
            CallStatus status,
            DateTimeOffset startedAt,
            DateTimeOffset? terminatedAt = null,
            CallDirection direction = CallDirection.Incoming,
            DateTimeOffset? establishedAt = null,
            long ringDurationSeconds = 0)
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
                EstablishedAtUtc = establishedAt,
                LastEventAtUtc = terminatedAt ?? startedAt,
                TerminatedAtUtc = terminatedAt,
                RingDurationSeconds = ringDurationSeconds,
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

        public async Task<CallServiceRecord?> GetPostCallRecordAsync(Guid callId)
        {
            await using var db = await _factory.CreateDbContextAsync();
            return await db.CallServiceRecords.AsNoTracking()
                .SingleOrDefaultAsync(value => value.CallId == callId);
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

    private sealed class RecordingOracleCatalogReader : IOracleCatalogReader
    {
        public OracleCatalogSnapshot Result { get; init; } = new([], [], []);
        public int CallCount { get; private set; }
        public string? DataSource { get; private set; }
        public string? UserId { get; private set; }
        public int? OfficeCode { get; private set; }

        public Task<OracleCatalogSnapshot> ReadAsync(
            string dataSource,
            string userId,
            string password,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal("senha-protegida", password);
            CallCount++;
            DataSource = dataSource;
            UserId = userId;
            return Task.FromResult(Result);
        }
    }

    private sealed class RecordingOracleServiceOrderSynchronizer : IOracleServiceOrderSynchronizer
    {
        public OracleServiceOrderSyncResult Result { get; init; } =
            new(OracleServiceOrderSyncStatuses.NotRequested);
        public int CallCount { get; private set; }
        public Guid? RecordId { get; private set; }

        public Task<OracleServiceOrderSyncResult> SynchronizeAsync(
            Guid callServiceRecordId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            RecordId = callServiceRecordId;
            return Task.FromResult(Result);
        }
    }

    private sealed class RecordingCommandService : IYealinkCommandService
    {
        public List<YealinkCommandRequest> Requests { get; } = [];

        public Task WarmUpAsync(
            Guid deviceId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<YealinkCommandResult> SendAsync(
            YealinkCommandRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(request);
            return Task.FromResult(new YealinkCommandResult(
                true,
                200,
                "Comando enviado.",
                TimeSpan.FromMilliseconds(10)));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingEventStore : IIncomingEventStore
    {
        public List<IncomingTelephonyEvent> SavedEvents { get; } = [];

        public ValueTask SaveReceivedAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SavedEvents.Add(incomingEvent);
            return ValueTask.CompletedTask;
        }

        public ValueTask MarkProcessedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        public ValueTask MarkFailedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, string failureCode, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
    }

    private sealed class RecordingEventChannel : IIncomingEventChannel
    {
        public List<IncomingTelephonyEvent> EnqueuedEvents { get; } = [];

        public ValueTask EnqueueAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnqueuedEvents.Add(incomingEvent);
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<IncomingTelephonyEvent> ReadAllAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.CompletedTask;
            yield break;
        }
    }
}
