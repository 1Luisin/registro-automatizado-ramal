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
        string? remoteIp = null) => new()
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
                ["ramal_local"] = [device.LocalExtension],
                ["local"] = [$"sip:{device.LocalExtension}@172.18.80.1"],
                ["remote"] = [$"sip:{remoteExtension}@172.18.80.1"],
                ["nome_remoto"] = ["Arthur"],
                ["call_id"] = [callId]
            }),
            ReceivedAtUtc = receivedAt,
            ProcessingStatus = RawEventProcessingStatus.Pending
        };
}
