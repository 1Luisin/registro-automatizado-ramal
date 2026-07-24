using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class SqlitePersistenceTests
{
    [Fact]
    public async Task DatabasePersistsRecordsAndCreatesRequiredIndexes()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var deviceId = Guid.NewGuid();
        var callId = Guid.NewGuid();
        var receivedAt = new DateTimeOffset(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Devices.Add(new Device
            {
                Id = deviceId,
                Name = "Yealink recepção",
                MacAddress = "805E0C22913E",
                IpAddress = "172.18.93.168",
                LocalExtension = "STJF-2199",
                CreatedAtUtc = receivedAt,
                UpdatedAtUtc = receivedAt
            });
            db.Calls.Add(new Call
            {
                Id = callId,
                DeviceId = deviceId,
                CallId = "45452",
                Direction = CallDirection.Incoming,
                Status = CallStatus.Finished,
                LocalExtension = "STJF-2199",
                RemoteExtension = "2197",
                StartedAtUtc = receivedAt,
                CreatedAtUtc = receivedAt,
                UpdatedAtUtc = receivedAt
            });
            db.RawEvents.Add(new RawEvent
            {
                DeviceId = deviceId,
                EventType = TelephonyEventType.Incoming,
                RawEventName = "INCOMING",
                CallId = "45452",
                RemoteIp = "172.18.93.168",
                QueryString = "?evento=INCOMING&call_id=45452",
                ParametersJson = "{\"evento\":[\"INCOMING\"]}",
                ReceivedAtUtc = receivedAt
            });
            await db.SaveChangesAsync();
        }

        await using (var reopened = await factory.CreateDbContextAsync())
        {
            var persistedDevice = await reopened.Devices.AsNoTracking().SingleAsync();
            var persistedCall = await reopened.Calls.AsNoTracking().SingleAsync();
            var persistedRawEvent = await reopened.RawEvents.AsNoTracking().SingleAsync();

            Assert.Equal("805E0C22913E", persistedDevice.MacAddress);
            Assert.Equal(callId, persistedCall.Id);
            Assert.Equal("2197", persistedCall.RemoteExtension);
            Assert.Equal("45452", persistedRawEvent.CallId);
        }

        var indexes = await ReadIndexesAsync(temporary.Paths.DatabasePath);
        Assert.Contains("IX_Devices_MacAddress", indexes);
        Assert.Contains("IX_Devices_IpAddress", indexes);
        Assert.Contains("IX_RawEvents_CallId", indexes);
        Assert.Contains("IX_Calls_CallId", indexes);
        Assert.Contains("IX_Calls_StartedAtUtc", indexes);
        Assert.Contains("IX_Calls_LocalExtension", indexes);
        Assert.Contains("IX_Calls_RemoteExtension", indexes);
        Assert.Contains("IX_Calls_Status", indexes);
        Assert.Contains("IX_Calls_Direction", indexes);
    }

    [Fact]
    public async Task DatabaseEnforcesUniqueMacAddressIndex()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var now = DateTimeOffset.UtcNow;

        await using var db = await factory.CreateDbContextAsync();
        db.Devices.AddRange(
            CreateDevice(Guid.NewGuid(), "Telefone A", "AABBCCDDEEFF", "172.18.93.10", now),
            CreateDevice(Guid.NewGuid(), "Telefone B", "AABBCCDDEEFF", "172.18.93.11", now));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task TelemetryUpdateCannotOverwriteConcurrentDeviceConfiguration()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var repository = new DeviceRepository(factory);
        var now = DateTimeOffset.UtcNow;
        var device = CreateDevice(
            Guid.NewGuid(),
            "Telefone seguro",
            "AABBCCDDEEFF",
            "172.18.93.10",
            now);
        device.AllowedSourceIp = "172.18.93.10";
        await repository.AddAsync(device);

        device.IsEnabled = false;
        device.IpAddress = "172.18.93.200";
        device.AllowedSourceIp = "172.18.93.200";
        device.AnswerCommand = "ANSWER-NEW";
        await repository.UpdateAsync(device);

        await repository.UpdateTelemetryAsync(new DeviceTelemetryUpdate(
            device.Id,
            now.AddMinutes(1),
            "SIP-T23G",
            "44.84.200.9",
            "STJF-2200",
            DeviceRegistrationStatus.Registered,
            now.AddMinutes(1)));

        var persisted = await repository.GetByIdAsync(device.Id);
        Assert.NotNull(persisted);
        Assert.False(persisted.IsEnabled);
        Assert.Equal("172.18.93.200", persisted.IpAddress);
        Assert.Equal("172.18.93.200", persisted.AllowedSourceIp);
        Assert.Equal("ANSWER-NEW", persisted.AnswerCommand);
        Assert.Equal("SIP-T23G", persisted.Model);
        Assert.Equal(DeviceRegistrationStatus.Registered, persisted.RegistrationStatus);
    }

    private static Device CreateDevice(
        Guid id,
        string name,
        string macAddress,
        string ipAddress,
        DateTimeOffset now) => new()
        {
            Id = id,
            Name = name,
            MacAddress = macAddress,
            IpAddress = ipAddress,
            LocalExtension = name,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

    private static async Task<HashSet<string>> ReadIndexesAsync(string databasePath)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND name IS NOT NULL;";
        await using var reader = await command.ExecuteReaderAsync();
        var indexes = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }
}
