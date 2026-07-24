using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class CallRepositoryTests
{
    [Fact]
    public async Task UpdateAsyncInsertsThenUpdatesHoldIntervalFromDetachedGraph()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        var deviceRepository = new DeviceRepository(factory);
        var callRepository = new CallRepository(factory);
        var startedAt = new DateTimeOffset(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);
        var call = new Call
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            CallId = "hold-detached-45452",
            Direction = CallDirection.Incoming,
            Status = CallStatus.InProgress,
            StartedAtUtc = startedAt,
            EstablishedAtUtc = startedAt.AddSeconds(6),
            LastEventAtUtc = startedAt.AddSeconds(6),
            CreatedAtUtc = startedAt,
            UpdatedAtUtc = startedAt.AddSeconds(6)
        };
        await deviceRepository.AddAsync(device, cancellationToken);
        await callRepository.AddAsync(call, cancellationToken);

        var detachedForInsert = await callRepository.GetByIdAsync(call.Id, cancellationToken);
        Assert.NotNull(detachedForInsert);
        var holdId = Guid.NewGuid();
        var holdStartedAt = startedAt.AddSeconds(8);
        detachedForInsert.HoldIntervals.Add(new HoldInterval
        {
            Id = holdId,
            CallId = call.Id,
            StartedAtUtc = holdStartedAt
        });
        detachedForInsert.Status = CallStatus.OnHold;
        detachedForInsert.LastEventAtUtc = holdStartedAt;
        detachedForInsert.UpdatedAtUtc = holdStartedAt;

        await callRepository.UpdateAsync(detachedForInsert, cancellationToken);

        var detachedForUpdate = await callRepository.GetByIdAsync(call.Id, cancellationToken);
        Assert.NotNull(detachedForUpdate);
        var insertedHold = Assert.Single(detachedForUpdate.HoldIntervals);
        Assert.Equal(holdId, insertedHold.Id);
        Assert.Null(insertedHold.EndedAtUtc);
        var holdEndedAt = holdStartedAt.AddSeconds(7);
        insertedHold.EndedAtUtc = holdEndedAt;
        insertedHold.DurationSeconds = 7;
        detachedForUpdate.Status = CallStatus.InProgress;
        detachedForUpdate.LastEventAtUtc = holdEndedAt;
        detachedForUpdate.UpdatedAtUtc = holdEndedAt;

        await callRepository.UpdateAsync(detachedForUpdate, cancellationToken);

        var persisted = await callRepository.GetByIdAsync(call.Id, cancellationToken);
        Assert.NotNull(persisted);
        var persistedHold = Assert.Single(persisted.HoldIntervals);
        Assert.Equal(holdId, persistedHold.Id);
        Assert.Equal(holdStartedAt, persistedHold.StartedAtUtc);
        Assert.Equal(holdEndedAt, persistedHold.EndedAtUtc);
        Assert.Equal(7, persistedHold.DurationSeconds);
        Assert.Equal(CallStatus.InProgress, persisted.Status);

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        Assert.Equal(1, await db.HoldIntervals.CountAsync(
            interval => interval.CallId == call.Id,
            cancellationToken));
    }
}
