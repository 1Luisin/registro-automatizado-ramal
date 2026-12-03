using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class PersistentTelephonyEventProcessorTests
{
    [Fact]
    public async Task TransferFinishedPublishesEndedAndReleasesCorrelationGate()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        await deviceRepository.AddAsync(device);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 });
        var publisher = new RecordingNotificationPublisher();
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            publisher,
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);
        var receivedAt = new DateTimeOffset(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);

        var incoming = await processor.ProcessAsync(
            CreateRawEvent(device, "INCOMING", "45452", "2197", receivedAt));
        var transferred = await processor.ProcessAsync(
            CreateRawEvent(device, "TRANSFER_FINISHED", "45452", "2197", receivedAt.AddSeconds(10)));

        Assert.True(incoming.Succeeded, incoming.Error);
        Assert.True(transferred.Succeeded, transferred.Error);
        Assert.NotNull(transferred.Call);
        Assert.Equal(CallStatus.Transferred, transferred.Call.Status);
        Assert.Equal(CallNotificationKind.Ended, publisher.Notifications[^1].Kind);
        Assert.Equal(0, processor.ActiveCorrelationGateCount);
    }

    [Fact]
    public async Task AnswerNewIncomingAsFirstEventCreatesConnectedIncomingCallAndPublishesIncomingNotification()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        await deviceRepository.AddAsync(device, cancellationToken);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 }, cancellationToken);
        var publisher = new RecordingNotificationPublisher();
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            publisher,
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);
        var answeredAt = new DateTimeOffset(2026, 7, 28, 18, 0, 0, TimeSpan.Zero);

        var result = await processor.ProcessAsync(
            CreateRawEvent(device, "ANSWER_NEW_INCOMING", "physical-pickup", "2197", answeredAt),
            cancellationToken);

        Assert.True(result.Succeeded, result.Error);
        Assert.NotNull(result.Call);
        Assert.Equal(CallDirection.Incoming, result.Call.Direction);
        Assert.Equal(CallStatus.InProgress, result.Call.Status);
        Assert.Equal(answeredAt, result.Call.EstablishedAtUtc);
        var notification = Assert.Single(publisher.Notifications);
        Assert.Equal(CallNotificationKind.Incoming, notification.Kind);
        Assert.Equal(result.Call.Id, notification.Call.Id);
    }

    [Fact]
    public async Task T23GUnholdSuffixUpdatesTheExistingHeldCall()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        await deviceRepository.AddAsync(device, cancellationToken);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 }, cancellationToken);
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            new RecordingNotificationPublisher(),
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);
        var receivedAt = new DateTimeOffset(2026, 12, 3, 13, 20, 57, TimeSpan.Zero);

        var incoming = await processor.ProcessAsync(
            CreateRawEvent(device, "INCOMING", "41996", "2197", receivedAt),
            cancellationToken);
        await processor.ProcessAsync(
            CreateRawEvent(device, "ESTABLISHED", "41996", "2197", receivedAt.AddSeconds(2)),
            cancellationToken);
        var held = await processor.ProcessAsync(
            CreateRawEvent(device, "HOLD", "41996", "2197", receivedAt.AddSeconds(4)),
            cancellationToken);
        var resumed = await processor.ProcessAsync(
            CreateRawEvent(device, "UNHOLD", "41996c", "2197", receivedAt.AddSeconds(6)),
            cancellationToken);

        Assert.True(incoming.Succeeded, incoming.Error);
        Assert.True(held.Succeeded, held.Error);
        Assert.True(resumed.Succeeded, resumed.Error);
        Assert.NotNull(incoming.Call);
        Assert.NotNull(held.Call);
        Assert.NotNull(resumed.Call);
        Assert.Equal(incoming.Call.Id, held.Call.Id);
        Assert.Equal(incoming.Call.Id, resumed.Call.Id);
        Assert.Equal("41996", resumed.Call.CallId);
        Assert.Equal(CallStatus.InProgress, resumed.Call.Status);
        Assert.Empty(await callRepository.FindByCorrelationAsync(device.Id, "41996c", cancellationToken));
        Assert.Single(await callRepository.FindByCorrelationAsync(device.Id, "41996", cancellationToken));
    }

    [Fact]
    public async Task ProcessAsyncSameCallIdFromTwoDevicesCreatesTwoIndependentCalls()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var firstDevice = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var secondDevice = TestDevices.Create("001565ABCDEF", "172.18.93.169");
        secondDevice.LocalExtension = "STJF-2200";
        await deviceRepository.AddAsync(firstDevice);
        await deviceRepository.AddAsync(secondDevice);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 });
        var publisher = new RecordingNotificationPublisher();
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            publisher,
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);
        var receivedAt = new DateTimeOffset(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);

        var firstResult = await processor.ProcessAsync(
            CreateRawIncoming(firstDevice, "45452", "2197", receivedAt));
        var secondResult = await processor.ProcessAsync(
            CreateRawIncoming(secondDevice, "45452", "2197", receivedAt.AddSeconds(1)));

        Assert.True(firstResult.Succeeded, firstResult.Error);
        Assert.True(secondResult.Succeeded, secondResult.Error);
        Assert.NotNull(firstResult.Call);
        Assert.NotNull(secondResult.Call);
        Assert.NotEqual(firstResult.Call.Id, secondResult.Call.Id);
        Assert.Equal(firstDevice.Id, firstResult.Call.DeviceId);
        Assert.Equal(secondDevice.Id, secondResult.Call.DeviceId);
        Assert.Equal("45452", firstResult.Call.CallId);
        Assert.Equal("45452", secondResult.Call.CallId);

        var firstCorrelations = await callRepository.FindByCorrelationAsync(firstDevice.Id, "45452");
        var secondCorrelations = await callRepository.FindByCorrelationAsync(secondDevice.Id, "45452");
        Assert.Single(firstCorrelations);
        Assert.Single(secondCorrelations);
        Assert.Equal(2, publisher.Notifications.Count);

        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(2, await db.Calls.CountAsync(call => call.CallId == "45452"));
    }

    [Fact]
    public async Task EventCannotChangeDeviceCommandDestinationFromPhoneIpParameter()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        await deviceRepository.AddAsync(device);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 });
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            new RecordingNotificationPublisher(),
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);

        var result = await processor.ProcessAsync(CreateRawEvent(
            device,
            "REGISTERED",
            "device-event",
            "2197",
            DateTimeOffset.UtcNow,
            phoneIp: "10.20.30.40"));

        Assert.True(result.Succeeded, result.Error);
        var persisted = await deviceRepository.GetByIdAsync(device.Id);
        Assert.NotNull(persisted);
        Assert.Equal("172.18.93.168", persisted.IpAddress);
    }

    [Fact]
    public async Task EventWithKnownDeviceIdIsRejectedWhenTransportSourceDoesNotMatch()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var victim = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var otherDevice = TestDevices.Create("001565ABCDEF", "172.18.93.169");
        await deviceRepository.AddAsync(victim);
        await deviceRepository.AddAsync(otherDevice);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 });
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            new RecordingNotificationPublisher(),
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);

        var forged = CreateRawEvent(
            victim,
            "INCOMING",
            "forged-call",
            "2197",
            DateTimeOffset.UtcNow,
            remoteIp: otherDevice.AllowedSourceIp);
        var result = await processor.ProcessAsync(forged);

        Assert.False(result.Succeeded);
        Assert.Null(result.Call);
        Assert.Empty(await callRepository.FindByCorrelationAsync(victim.Id, "forged-call"));
    }

    [Fact]
    public async Task SimulationPersistsCallWithoutUpdatingDeviceTelemetryOrLastSeen()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var baselineSeen = new DateTimeOffset(2026, 7, 20, 12, 0, 0, TimeSpan.Zero);
        var baselineUpdated = new DateTimeOffset(2026, 7, 20, 12, 1, 0, TimeSpan.Zero);
        device.LastSeenUtc = baselineSeen;
        device.UpdatedAtUtc = baselineUpdated;
        await deviceRepository.AddAsync(device, cancellationToken);
        using var settings = new JsonSettingsStore(temporary.Paths);
        await settings.SaveAsync(new TelefoniaSettings { CorrelationWindowHours = 12 }, cancellationToken);
        var processor = new PersistentTelephonyEventProcessor(
            deviceRepository,
            callRepository,
            new RecordingNotificationPublisher(),
            settings,
            TimeProvider.System,
            NullLogger<PersistentTelephonyEventProcessor>.Instance);
        var simulationTime = baselineSeen.AddDays(1);

        var simulated = await processor.ProcessAsync(CreateRawEvent(
            device,
            "INCOMING",
            "SIM-telemetry-isolation",
            "2197",
            simulationTime,
            model: "SIMULATED-MODEL",
            firmware: "SIMULATED-FIRMWARE",
            localExtension: "SIM-9999"), cancellationToken);

        Assert.True(simulated.Succeeded, simulated.Error);
        Assert.NotNull(simulated.Call);
        Assert.Single(await callRepository.FindByCorrelationAsync(
            device.Id,
            "SIM-telemetry-isolation",
            cancellationToken));
        var afterSimulation = await deviceRepository.GetByIdAsync(device.Id, cancellationToken);
        Assert.NotNull(afterSimulation);
        Assert.Equal(baselineSeen, afterSimulation.LastSeenUtc);
        Assert.Equal(baselineUpdated, afterSimulation.UpdatedAtUtc);
        Assert.Equal("SIP-T23G", afterSimulation.Model);
        Assert.Equal("44.84.200.8", afterSimulation.Firmware);
        Assert.Equal("STJF-2199", afterSimulation.LocalExtension);

        var realTime = simulationTime.AddMinutes(1);
        var real = await processor.ProcessAsync(CreateRawEvent(
            device,
            "INCOMING",
            "real-telemetry-update",
            "2197",
            realTime,
            model: "REAL-MODEL",
            firmware: "REAL-FIRMWARE",
            localExtension: "STJF-2200"), cancellationToken);

        Assert.True(real.Succeeded, real.Error);
        var afterRealEvent = await deviceRepository.GetByIdAsync(device.Id, cancellationToken);
        Assert.NotNull(afterRealEvent);
        Assert.Equal(realTime, afterRealEvent.LastSeenUtc);
        Assert.Equal("REAL-MODEL", afterRealEvent.Model);
        Assert.Equal("REAL-FIRMWARE", afterRealEvent.Firmware);
        Assert.Equal("STJF-2200", afterRealEvent.LocalExtension);
    }

    private static RawEvent CreateRawIncoming(
        Device device,
        string callId,
        string remoteExtension,
        DateTimeOffset receivedAt)
        => CreateRawEvent(device, "INCOMING", callId, remoteExtension, receivedAt);

    private static RawEvent CreateRawEvent(
        Device device,
        string eventName,
        string callId,
        string remoteExtension,
        DateTimeOffset receivedAt,
        string? phoneIp = null,
        string? remoteIp = null,
        string? model = null,
        string? firmware = null,
        string? localExtension = null) => new()
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            EventType = TelephonyEventType.Incoming,
            RawEventName = eventName,
            CallId = callId,
            RemoteIp = remoteIp ?? device.IpAddress,
            QueryString = $"?evento={eventName}&call_id={callId}",
            ParametersJson = JsonSerializer.Serialize(new Dictionary<string, string[]>
            {
                ["evento"] = [eventName],
                ["mac"] = [device.MacAddress],
                ["ip_tel"] = [phoneIp ?? device.IpAddress],
                ["modelo"] = [model ?? device.Model ?? string.Empty],
                ["firmware"] = [firmware ?? device.Firmware ?? string.Empty],
                ["ramal_local"] = [localExtension ?? device.LocalExtension],
                ["local"] = [$"sip:{localExtension ?? device.LocalExtension}@172.18.80.1"],
                ["remote"] = [$"sip:{remoteExtension}@172.18.80.1"],
                ["nome_remoto"] = ["Arthur"],
                ["call_id"] = [callId]
            }),
            ReceivedAtUtc = receivedAt,
            ProcessingStatus = RawEventProcessingStatus.Pending
        };
}
