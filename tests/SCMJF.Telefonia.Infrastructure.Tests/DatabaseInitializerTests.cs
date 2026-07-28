using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public async Task StartupMarksCallsInheritedFromThePreviousSessionAsIncomplete()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = CreateUninitializedFactory(temporary);
        var initializer = new DatabaseInitializer(
            factory,
            TimeProvider.System,
            NullLogger<DatabaseInitializer>.Instance);
        var cancellationToken = TestContext.Current.CancellationToken;

        await initializer.InitializeAsync(cancellationToken);

        var startedAt = new DateTimeOffset(2026, 7, 28, 13, 24, 8, TimeSpan.Zero);
        var updatedAt = startedAt.AddMinutes(2);
        Guid[] activeCallIds;
        Guid finishedCallId;
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            var deviceId = await db.Devices.Select(device => device.Id).SingleAsync(cancellationToken);
            var activeStatuses = new[]
            {
                CallStatus.Ringing,
                CallStatus.Dialing,
                CallStatus.Answered,
                CallStatus.InProgress,
                CallStatus.OnHold
            };
            var activeCalls = activeStatuses.Select((status, index) => new Call
            {
                Id = Guid.NewGuid(),
                DeviceId = deviceId,
                CallId = $"orphan-{index}",
                CorrelationOccurrence = 1,
                Direction = CallDirection.Incoming,
                Status = status,
                StartedAtUtc = startedAt,
                LastEventAtUtc = updatedAt,
                TerminatedAtUtc = null,
                CreatedAtUtc = startedAt,
                UpdatedAtUtc = updatedAt
            }).ToArray();
            var finishedCall = new Call
            {
                Id = Guid.NewGuid(),
                DeviceId = deviceId,
                CallId = "finished",
                CorrelationOccurrence = 1,
                Direction = CallDirection.Outgoing,
                Status = CallStatus.Finished,
                StartedAtUtc = startedAt,
                LastEventAtUtc = updatedAt,
                TerminatedAtUtc = updatedAt,
                CreatedAtUtc = startedAt,
                UpdatedAtUtc = updatedAt
            };
            db.Calls.AddRange(activeCalls);
            db.Calls.Add(finishedCall);
            await db.SaveChangesAsync(cancellationToken);
            activeCallIds = activeCalls.Select(call => call.Id).ToArray();
            finishedCallId = finishedCall.Id;
        }

        await initializer.InitializeAsync(cancellationToken);
        await initializer.InitializeAsync(cancellationToken);

        await using var verification = await factory.CreateDbContextAsync(cancellationToken);
        var recoveredCalls = await verification.Calls.AsNoTracking()
            .Where(call => activeCallIds.Contains(call.Id))
            .OrderBy(call => call.CallId)
            .ToListAsync(cancellationToken);
        Assert.Equal(activeCallIds.Length, recoveredCalls.Count);
        Assert.All(recoveredCalls, call =>
        {
            Assert.Equal(CallStatus.Incomplete, call.Status);
            Assert.Null(call.TerminatedAtUtc);
            Assert.Equal(startedAt, call.StartedAtUtc);
            Assert.Equal(updatedAt, call.LastEventAtUtc);
            Assert.Equal(updatedAt, call.UpdatedAtUtc);
        });

        var finished = await verification.Calls.AsNoTracking()
            .SingleAsync(call => call.Id == finishedCallId, cancellationToken);
        Assert.Equal(CallStatus.Finished, finished.Status);
        Assert.Equal(updatedAt, finished.TerminatedAtUtc);
        Assert.Equal(updatedAt, finished.UpdatedAtUtc);
    }

    private static TestDbContextFactory CreateUninitializedFactory(TemporaryApplicationDirectory temporary)
    {
        temporary.Paths.EnsureCreated();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = temporary.Paths.DatabasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
            .UseSqlite(connectionString)
            .Options;
        return new TestDbContextFactory(options);
    }
}
