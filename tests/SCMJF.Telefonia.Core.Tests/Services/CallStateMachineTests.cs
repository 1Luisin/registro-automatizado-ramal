using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Parsing;
using SCMJF.Telefonia.Core.Services;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class CallStateMachineTests
{
    private readonly CallStateMachine _machine = new();

    [Fact]
    public void Apply_EstablishedBeforeIncomingCreatesAndCompletesProvisionalCall()
    {
        var call = NewCall();
        _machine.Apply(call, Event(TelephonyEventType.Established, At(20)));
        _machine.Apply(call, Event(TelephonyEventType.Incoming, At(14), includeDetails: true));

        Assert.Equal(CallDirection.Incoming, call.Direction);
        Assert.Equal(CallStatus.InProgress, call.Status);
        Assert.Equal(At(14), call.StartedAtUtc);
        Assert.Equal(At(20), call.EstablishedAtUtc);
        Assert.Equal("STJF-2199", call.LocalExtension);
        Assert.Equal("2197", call.RemoteExtension);
        Assert.Equal(6, call.RingDurationSeconds);
    }

    [Fact]
    public void Apply_DuplicateEventsAreIdempotent()
    {
        var call = NewCall();
        var incoming = Event(TelephonyEventType.Incoming, At(0));
        var established = Event(TelephonyEventType.Established, At(5));
        var hold = Event(TelephonyEventType.Hold, At(10));

        _machine.Apply(call, incoming);
        _machine.Apply(call, established);
        _machine.Apply(call, hold);
        var duplicate = _machine.Apply(call, hold);

        Assert.False(duplicate.Changed);
        Assert.Single(call.HoldIntervals);
        Assert.Equal(At(5), call.EstablishedAtUtc);
    }

    [Fact]
    public void Apply_HoldAndUnholdSubtractWaitFromTalkTime()
    {
        var call = ApplySequence(
            Event(TelephonyEventType.Incoming, At(0)),
            Event(TelephonyEventType.Established, At(5)),
            Event(TelephonyEventType.Hold, At(10)),
            Event(TelephonyEventType.Unhold, At(15)),
            Event(TelephonyEventType.Terminated, At(25)));

        var interval = Assert.Single(call.HoldIntervals);
        Assert.Equal(At(10), interval.StartedAtUtc);
        Assert.Equal(At(15), interval.EndedAtUtc);
        Assert.Equal(5, call.RingDurationSeconds);
        Assert.Equal(20, call.ConnectedDurationSeconds);
        Assert.Equal(5, call.HoldDurationSeconds);
        Assert.Equal(15, call.TalkDurationSeconds);
        Assert.Equal(25, call.TotalDurationSeconds);
    }

    [Fact]
    public void Apply_TerminatedClosesHoldWithoutUnhold()
    {
        var call = ApplySequence(
            Event(TelephonyEventType.Incoming, At(0)),
            Event(TelephonyEventType.Established, At(5)),
            Event(TelephonyEventType.Hold, At(10)),
            Event(TelephonyEventType.Terminated, At(25)));

        var interval = Assert.Single(call.HoldIntervals);
        Assert.Equal(At(25), interval.EndedAtUtc);
        Assert.Equal(15, interval.DurationSeconds);
        Assert.Equal(15, call.HoldDurationSeconds);
        Assert.Equal(5, call.TalkDurationSeconds);
    }

    [Fact]
    public void Apply_DelayedUnholdShortensIntervalClosedByTermination()
    {
        var call = ApplySequence(
            Event(TelephonyEventType.Incoming, At(0)),
            Event(TelephonyEventType.Established, At(5)),
            Event(TelephonyEventType.Hold, At(10)),
            Event(TelephonyEventType.Terminated, At(25)),
            Event(TelephonyEventType.Unhold, At(15)));

        var interval = Assert.Single(call.HoldIntervals);
        Assert.Equal(At(15), interval.EndedAtUtc);
        Assert.Equal(5, call.HoldDurationSeconds);
        Assert.Equal(15, call.TalkDurationSeconds);
        Assert.Equal(CallStatus.Finished, call.Status);
    }

    [Theory]
    [InlineData(TelephonyEventType.Missed, CallDirection.Incoming, CallStatus.Missed)]
    [InlineData(TelephonyEventType.Rejected, CallDirection.Incoming, CallStatus.Rejected)]
    [InlineData(TelephonyEventType.CancelOut, CallDirection.Outgoing, CallStatus.CanceledLocally)]
    [InlineData(TelephonyEventType.RemoteBusy, CallDirection.Outgoing, CallStatus.RemoteBusy)]
    [InlineData(TelephonyEventType.RemoteCanceled, CallDirection.Incoming, CallStatus.CanceledByCaller)]
    public void Apply_NormalizesTerminalOutcomes(
        TelephonyEventType terminalEvent,
        CallDirection direction,
        CallStatus expectedStatus)
    {
        var initial = direction == CallDirection.Outgoing
            ? TelephonyEventType.Outgoing
            : TelephonyEventType.Incoming;

        var call = ApplySequence(Event(initial, At(0)), Event(terminalEvent, At(8)));

        Assert.Equal(direction, call.Direction);
        Assert.Equal(expectedStatus, call.Status);
        Assert.Equal(8, call.TotalDurationSeconds);
        Assert.Equal(0, call.ConnectedDurationSeconds);
        Assert.Equal(0, call.TalkDurationSeconds);
    }

    [Fact]
    public void Apply_OutgoingEstablishedAndTerminatedIsFinished()
    {
        var call = ApplySequence(
            Event(TelephonyEventType.Outgoing, At(0)),
            Event(TelephonyEventType.Established, At(3)),
            Event(TelephonyEventType.Terminated, At(13)));

        Assert.Equal(CallDirection.Outgoing, call.Direction);
        Assert.Equal(CallStatus.Finished, call.Status);
        Assert.Equal(3, call.RingDurationSeconds);
        Assert.Equal(10, call.TalkDurationSeconds);
    }

    [Fact]
    public void Apply_TransferMetadataSurvivesTermination()
    {
        var call = ApplySequence(
            Event(TelephonyEventType.Incoming, At(0)),
            Event(TelephonyEventType.Established, At(2)),
            Event(TelephonyEventType.AttendedTransfer, At(6)),
            Event(TelephonyEventType.TransferFinished, At(8)),
            Event(TelephonyEventType.Terminated, At(9)));

        Assert.True(call.WasTransferred);
        Assert.Equal(CallTransferType.Attended, call.TransferType);
        Assert.Equal(CallStatus.Transferred, call.Status);
    }

    [Fact]
    public void Apply_RejectsEventFromAnotherCallId()
    {
        var call = NewCall();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            _machine.Apply(call, Event(TelephonyEventType.Incoming, At(0), callId: "other")));

        Assert.Contains("call_id", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private Call ApplySequence(params ParsedTelephonyEvent[] events)
    {
        var call = NewCall();
        foreach (var item in events)
        {
            _machine.Apply(call, item);
        }

        return call;
    }

    private static Call NewCall() => new()
    {
        Id = Guid.Parse("f8f6690d-423e-4da7-a744-8550651063fd"),
        DeviceId = Guid.Parse("63f04678-792a-4f8a-adb0-a0ccbaf345e4"),
        CallId = "45452",
        CorrelationOccurrence = 1
    };

    private static ParsedTelephonyEvent Event(
        TelephonyEventType eventType,
        DateTimeOffset at,
        bool includeDetails = false,
        string callId = "45452") => new()
        {
            EventType = eventType,
            RawEventName = TelephonyEventParser.ToActionUrlName(eventType),
            ReceivedAtUtc = at,
            CallId = callId,
            LocalExtension = includeDetails ? "STJF-2199" : null,
            RemoteExtension = includeDetails ? "2197" : null,
            DisplayedRemoteName = includeDetails ? "Arthur" : null
        };

    private static DateTimeOffset At(int seconds) =>
        new DateTimeOffset(2026, 7, 24, 17, 21, 0, TimeSpan.Zero).AddSeconds(seconds);
}
