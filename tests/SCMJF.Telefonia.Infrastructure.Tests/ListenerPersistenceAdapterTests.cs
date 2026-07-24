using System.Text.Json;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class ListenerPersistenceAdapterTests
{
    [Fact]
    public async Task SaveReceivedPersistsSanitizedEventAndResolvesDeviceByMac()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var deviceRepository = new DeviceRepository(factory);
        var rawEventRepository = new RawEventRepository(factory);
        await deviceRepository.AddAsync(device);
        var adapter = new ListenerPersistenceAdapter(rawEventRepository, deviceRepository);
        var receivedAt = new DateTimeOffset(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);
        var incoming = CreateIncomingEvent(receivedAt, "80:5e:0c:22:91:3e", device.AllowedSourceIp!);

        await adapter.SaveReceivedAsync(incoming, CancellationToken.None);

        var persisted = await rawEventRepository.GetByIdAsync(incoming.Id);
        Assert.NotNull(persisted);
        Assert.Equal(device.Id, persisted.DeviceId);
        Assert.Equal(TelephonyEventType.Incoming, persisted.EventType);
        Assert.Equal(RawEventProcessingStatus.Pending, persisted.ProcessingStatus);
        Assert.Equal("45452", persisted.CallId);
        Assert.Equal(receivedAt, persisted.ReceivedAtUtc);
        var parameters = Assert.IsType<Dictionary<string, string[]>>(
            JsonSerializer.Deserialize<Dictionary<string, string[]>>(persisted.ParametersJson));
        Assert.Equal("[REDACTED]", Assert.Single(parameters["token"]));
        Assert.Equal("preservado", Assert.Single(parameters["parametro_futuro"]));

        var processedAt = receivedAt.AddSeconds(1);
        await adapter.MarkProcessedAsync(incoming.Id, processedAt, CancellationToken.None);
        persisted = await rawEventRepository.GetByIdAsync(incoming.Id);
        Assert.NotNull(persisted);
        Assert.Equal(RawEventProcessingStatus.Processed, persisted.ProcessingStatus);
        Assert.Equal(processedAt, persisted.ProcessedAtUtc);

        await adapter.MarkFailedAsync(incoming.Id, processedAt.AddSeconds(1), "PROCESSING_ERROR", CancellationToken.None);
        persisted = await rawEventRepository.GetByIdAsync(incoming.Id);
        Assert.NotNull(persisted);
        Assert.Equal(RawEventProcessingStatus.Failed, persisted.ProcessingStatus);
        Assert.Equal("PROCESSING_ERROR", persisted.ProcessingError);
    }

    [Fact]
    public async Task SaveReceivedWithInvalidMacFallsBackToAllowedSourceIp()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var deviceRepository = new DeviceRepository(factory);
        var rawEventRepository = new RawEventRepository(factory);
        await deviceRepository.AddAsync(device);
        var adapter = new ListenerPersistenceAdapter(rawEventRepository, deviceRepository);
        var incoming = CreateIncomingEvent(DateTimeOffset.UtcNow, "mac-invalido", device.AllowedSourceIp!);

        await adapter.SaveReceivedAsync(incoming, CancellationToken.None);

        var persisted = await rawEventRepository.GetByIdAsync(incoming.Id);
        Assert.NotNull(persisted);
        Assert.Equal(device.Id, persisted.DeviceId);
    }

    [Fact]
    public async Task SaveReceivedDoesNotAssociateMacClaimedFromAnotherAllowedDevice()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var sourceDevice = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var claimedDevice = TestDevices.Create("001565ABCDEF", "172.18.93.169");
        var deviceRepository = new DeviceRepository(factory);
        var rawEventRepository = new RawEventRepository(factory);
        await deviceRepository.AddAsync(sourceDevice);
        await deviceRepository.AddAsync(claimedDevice);
        var adapter = new ListenerPersistenceAdapter(rawEventRepository, deviceRepository);
        var incoming = CreateIncomingEvent(
            DateTimeOffset.UtcNow,
            claimedDevice.MacAddress,
            sourceDevice.AllowedSourceIp!);

        await adapter.SaveReceivedAsync(incoming, CancellationToken.None);

        var persisted = await rawEventRepository.GetByIdAsync(incoming.Id);
        Assert.NotNull(persisted);
        Assert.Null(persisted.DeviceId);
    }

    [Fact]
    public async Task RepositoryRejectsDuplicateSourceIpForEnabledDevices()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var repository = new DeviceRepository(factory);
        var first = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var duplicateSource = TestDevices.Create("001565ABCDEF", "172.18.93.169");
        duplicateSource.AllowedSourceIp = "::ffff:172.18.93.168";
        await repository.AddAsync(first);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AddAsync(duplicateSource));

        Assert.Contains("outro telefone habilitado", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static IncomingTelephonyEvent CreateIncomingEvent(
        DateTimeOffset receivedAt,
        string macAddress,
        string remoteIp) => new()
        {
            Id = Guid.NewGuid(),
            ReceivedAtUtc = receivedAt,
            RemoteIp = remoteIp,
            RawEventName = "INCOMING",
            EventName = "INCOMING",
            IsKnownEvent = true,
            MacAddress = macAddress,
            PhoneIp = "172.18.93.168",
            Model = "SIP-T23G",
            Firmware = "44.84.200.8",
            LocalExtension = "STJF-2199",
            LocalUri = "sip:STJF-2199@172.18.80.1",
            RemoteUri = "sip:2197@172.18.80.1",
            RemoteDisplayName = "Arthur",
            CallId = "45452",
            CallerId = "Arthur",
            QueryString = "?evento=INCOMING&call_id=45452&token=%5BREDACTED%5D",
            Parameters = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["evento"] = ["INCOMING"],
                ["call_id"] = ["45452"],
                ["token"] = ["[REDACTED]"],
                ["parametro_futuro"] = ["preservado"]
            },
            AdditionalParameters = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["parametro_futuro"] = ["preservado"]
            }
        };
}

internal static class TestDevices
{
    public static SCMJF.Telefonia.Core.Entities.Device Create(string macAddress, string ipAddress)
    {
        var now = DateTimeOffset.UtcNow;
        return new SCMJF.Telefonia.Core.Entities.Device
        {
            Id = Guid.NewGuid(),
            Name = $"Yealink {ipAddress}",
            MacAddress = macAddress,
            IpAddress = ipAddress,
            AllowedSourceIp = ipAddress,
            LocalExtension = "STJF-2199",
            Model = "SIP-T23G",
            Firmware = "44.84.200.8",
            IsEnabled = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }
}
