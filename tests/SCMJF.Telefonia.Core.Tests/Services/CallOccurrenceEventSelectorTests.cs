using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Services;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class CallOccurrenceEventSelectorTests
{
    [Fact]
    public void SelectScopesEventsToTheCorrectReusedCallIdOccurrence()
    {
        var deviceId = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        var first = CreateCall(deviceId, "reused-id", 1, start, start.AddMinutes(5));
        var second = CreateCall(deviceId, "reused-id", 2, start.AddHours(24), start.AddHours(24).AddMinutes(5));
        var firstIncoming = CreateRawEvent(deviceId, "reused-id", start);
        var firstEnded = CreateRawEvent(deviceId, "reused-id", start.AddMinutes(5));
        var secondIncoming = CreateRawEvent(deviceId, "reused-id", start.AddHours(24));
        var secondEnded = CreateRawEvent(deviceId, "reused-id", start.AddHours(24).AddMinutes(5));
        var wrongDevice = CreateRawEvent(Guid.NewGuid(), "reused-id", start.AddMinutes(1));
        var selector = new CallOccurrenceEventSelector();

        var selected = selector.Select(
            first,
            [first, second],
            [secondEnded, firstIncoming, wrongDevice, secondIncoming, firstEnded],
            TimeSpan.FromHours(6));

        Assert.Collection(
            selected,
            value => Assert.Equal(firstIncoming.Id, value.Id),
            value => Assert.Equal(firstEnded.Id, value.Id));
    }

    private static Call CreateCall(
        Guid deviceId,
        string callId,
        int occurrence,
        DateTimeOffset startedAt,
        DateTimeOffset terminatedAt) => new()
        {
            Id = Guid.NewGuid(),
            DeviceId = deviceId,
            CallId = callId,
            CorrelationOccurrence = occurrence,
            StartedAtUtc = startedAt,
            LastEventAtUtc = terminatedAt,
            TerminatedAtUtc = terminatedAt,
            CreatedAtUtc = startedAt,
            UpdatedAtUtc = terminatedAt
        };

    private static RawEvent CreateRawEvent(Guid deviceId, string callId, DateTimeOffset receivedAt) => new()
    {
        Id = Guid.NewGuid(),
        DeviceId = deviceId,
        CallId = callId,
        RawEventName = "EVENT",
        QueryString = string.Empty,
        ParametersJson = "{}",
        ReceivedAtUtc = receivedAt
    };
}
