using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class SqliteDateTimeOffsetQueryTests
{
    [Fact]
    public async Task CallDateQueryFiltersAndOrdersOnServerUsingUtcIntegerStorage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var olderId = Guid.NewGuid();
        var middleId = Guid.NewGuid();
        var newerId = Guid.NewGuid();
        var older = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.FromHours(-3));
        var middle = new DateTimeOffset(2026, 7, 24, 16, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 7, 24, 14, 30, 0, TimeSpan.FromHours(-3));
        var cutoff = new DateTimeOffset(2026, 7, 24, 15, 30, 0, TimeSpan.Zero);

        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            db.Devices.Add(device);
            db.Calls.AddRange(
                CreateCall(olderId, device.Id, "date-1", older),
                CreateCall(middleId, device.Id, "date-2", middle),
                CreateCall(newerId, device.Id, "date-3", newer));
            await db.SaveChangesAsync(cancellationToken);
        }

        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            var query = db.Calls.AsNoTracking()
                .Where(call => call.StartedAtUtc >= cutoff)
                .OrderByDescending(call => call.StartedAtUtc)
                .Take(12);
            var sql = query.ToQueryString();
            var calls = await query.ToListAsync(cancellationToken);

            Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Equal([newerId, middleId], calls.Select(call => call.Id));
            Assert.Equal(newer.ToUniversalTime(), calls[0].StartedAtUtc);
            Assert.Equal(middle.ToUniversalTime(), calls[1].StartedAtUtc);
        }

        Assert.Equal("integer", await ReadStartedAtStorageTypeAsync(
            temporary.Paths.DatabasePath,
            cancellationToken));
    }

    private static Call CreateCall(
        Guid id,
        Guid deviceId,
        string callId,
        DateTimeOffset startedAt) => new()
        {
            Id = id,
            DeviceId = deviceId,
            CallId = callId,
            Direction = CallDirection.Incoming,
            Status = CallStatus.Finished,
            StartedAtUtc = startedAt,
            TerminatedAtUtc = startedAt.AddMinutes(1),
            CreatedAtUtc = startedAt,
            UpdatedAtUtc = startedAt
        };

    private static async Task<string> ReadStartedAtStorageTypeAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT typeof(StartedAtUtc) FROM Calls LIMIT 1;";
        return Assert.IsType<string>(await command.ExecuteScalarAsync(cancellationToken));
    }
}
