using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Services;

public sealed class CallStateMachine
{
    public CallStateTransitionResult Apply(Call call, ParsedTelephonyEvent telephonyEvent)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(telephonyEvent);

        var previousStatus = call.Status;
        if (!telephonyEvent.IsCallEvent)
        {
            return new CallStateTransitionResult(false, previousStatus, call.Status, telephonyEvent.EventType);
        }

        EnsureSameCorrelation(call, telephonyEvent);
        var before = Capture(call);
        var eventTime = telephonyEvent.ReceivedAtUtc.ToUniversalTime();

        ApplyCommonData(call, telephonyEvent, eventTime);
        switch (telephonyEvent.EventType)
        {
            case TelephonyEventType.Incoming:
                SetDirectionIfUnknown(call, CallDirection.Incoming);
                if (call.EstablishedAtUtc is null && call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.Ringing;
                }

                break;

            case TelephonyEventType.Outgoing:
                SetDirectionIfUnknown(call, CallDirection.Outgoing);
                if (call.EstablishedAtUtc is null && call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.Dialing;
                }

                break;

            case TelephonyEventType.Established:
                call.EstablishedAtUtc = Earliest(call.EstablishedAtUtc, eventTime);
                if (call.TerminatedAtUtc is null)
                {
                    call.Status = HasOpenHold(call) ? CallStatus.OnHold : CallStatus.InProgress;
                }

                break;

            case TelephonyEventType.Hold:
                ApplyHold(call, eventTime);
                break;

            case TelephonyEventType.Unhold:
                ApplyUnhold(call, eventTime);
                break;

            case TelephonyEventType.Terminated:
                ApplyTerminal(call, eventTime, CallStatus.Finished);
                break;

            case TelephonyEventType.Missed:
                SetDirectionIfUnknown(call, CallDirection.Incoming);
                ApplyTerminal(call, eventTime, CallStatus.Missed);
                break;

            case TelephonyEventType.Rejected:
                SetDirectionIfUnknown(call, CallDirection.Incoming);
                ApplyTerminal(call, eventTime, CallStatus.Rejected);
                break;

            case TelephonyEventType.RemoteCanceled:
                ApplyTerminal(call, eventTime, CallStatus.CanceledByCaller);
                break;

            case TelephonyEventType.CancelOut:
                SetDirectionIfUnknown(call, CallDirection.Outgoing);
                ApplyTerminal(call, eventTime, CallStatus.CanceledLocally);
                break;

            case TelephonyEventType.RemoteBusy:
                SetDirectionIfUnknown(call, CallDirection.Outgoing);
                ApplyTerminal(call, eventTime, CallStatus.RemoteBusy);
                break;

            case TelephonyEventType.Transfer:
                ApplyTransfer(call, CallTransferType.Generic);
                break;

            case TelephonyEventType.BlindTransfer:
                ApplyTransfer(call, CallTransferType.Blind);
                break;

            case TelephonyEventType.AttendedTransfer:
                ApplyTransfer(call, CallTransferType.Attended);
                break;

            case TelephonyEventType.TransferFinished:
                call.WasTransferred = true;
                if (call.TransferType == CallTransferType.None)
                {
                    call.TransferType = CallTransferType.Generic;
                }

                if (call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.Transferred;
                }

                break;

            case TelephonyEventType.TransferFailed:
                if (call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.TransferFailed;
                }

                break;

            case TelephonyEventType.ForwardIncoming:
                SetDirectionIfUnknown(call, CallDirection.Incoming);
                if (call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.Forwarded;
                }

                break;

            case TelephonyEventType.AnswerNewIncoming:
                SetDirectionIfUnknown(call, CallDirection.Incoming);
                call.EstablishedAtUtc = Earliest(call.EstablishedAtUtc, eventTime);
                if (call.TerminatedAtUtc is null)
                {
                    call.Status = CallStatus.InProgress;
                }

                break;
        }

        CloseOpenHoldsAtTermination(call);
        CallDurationCalculator.UpdateStoredDurations(call, call.TerminatedAtUtc ?? call.LastEventAtUtc);

        var changed = before != Capture(call);
        if (changed && (call.UpdatedAtUtc == default || eventTime > call.UpdatedAtUtc))
        {
            call.UpdatedAtUtc = eventTime;
        }

        return new CallStateTransitionResult(changed, previousStatus, call.Status, telephonyEvent.EventType);
    }

    private static void EnsureSameCorrelation(Call call, ParsedTelephonyEvent telephonyEvent)
    {
        if (string.IsNullOrWhiteSpace(telephonyEvent.CallId))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(call.CallId))
        {
            call.CallId = telephonyEvent.CallId;
            return;
        }

        if (!string.Equals(call.CallId, telephonyEvent.CallId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("O evento pertence a outro call_id e não pode alterar esta ligação.");
        }
    }

    private static void ApplyCommonData(Call call, ParsedTelephonyEvent telephonyEvent, DateTimeOffset eventTime)
    {
        call.StartedAtUtc = Earliest(call.StartedAtUtc, eventTime);
        call.LastEventAtUtc = Latest(call.LastEventAtUtc, eventTime);
        if (call.CreatedAtUtc == default)
        {
            call.CreatedAtUtc = eventTime;
        }

        if (string.IsNullOrWhiteSpace(call.LocalExtension) && !string.IsNullOrWhiteSpace(telephonyEvent.LocalExtension))
        {
            call.LocalExtension = telephonyEvent.LocalExtension;
        }

        if (string.IsNullOrWhiteSpace(call.RemoteExtension) && !string.IsNullOrWhiteSpace(telephonyEvent.RemoteExtension))
        {
            call.RemoteExtension = telephonyEvent.RemoteExtension;
        }

        if (string.IsNullOrWhiteSpace(call.DisplayedRemoteName) && !string.IsNullOrWhiteSpace(telephonyEvent.DisplayedRemoteName))
        {
            call.DisplayedRemoteName = telephonyEvent.DisplayedRemoteName;
        }

        if (string.IsNullOrWhiteSpace(call.CallerIdRaw) && !string.IsNullOrWhiteSpace(telephonyEvent.CallerId))
        {
            call.CallerIdRaw = telephonyEvent.CallerId;
        }

        if (string.IsNullOrWhiteSpace(call.LocalUriRaw) && !string.IsNullOrWhiteSpace(telephonyEvent.LocalUri))
        {
            call.LocalUriRaw = telephonyEvent.LocalUri;
        }

        if (string.IsNullOrWhiteSpace(call.RemoteUriRaw) && !string.IsNullOrWhiteSpace(telephonyEvent.RemoteUri))
        {
            call.RemoteUriRaw = telephonyEvent.RemoteUri;
        }
    }

    private static void ApplyHold(Call call, DateTimeOffset eventTime)
    {
        if (call.TerminatedAtUtc is { } terminatedAt && eventTime >= terminatedAt)
        {
            return;
        }

        if (call.HoldIntervals.Any(interval =>
                interval.StartedAtUtc <= eventTime &&
                (interval.EndedAtUtc is null || interval.EndedAtUtc >= eventTime)))
        {
            return;
        }

        call.HoldIntervals.Add(new HoldInterval
        {
            CallId = call.Id,
            StartedAtUtc = eventTime,
            EndedAtUtc = call.TerminatedAtUtc
        });

        if (call.TerminatedAtUtc is null)
        {
            call.Status = CallStatus.OnHold;
        }
    }

    private static void ApplyUnhold(Call call, DateTimeOffset eventTime)
    {
        var openInterval = call.HoldIntervals
            .Where(interval => interval.EndedAtUtc is null && interval.StartedAtUtc <= eventTime)
            .OrderByDescending(interval => interval.StartedAtUtc)
            .FirstOrDefault();

        if (openInterval is not null)
        {
            openInterval.EndedAtUtc = call.TerminatedAtUtc is { } terminatedAt && terminatedAt < eventTime
                ? terminatedAt
                : eventTime;
        }
        else
        {
            var intervalClosedByLaterEvent = call.HoldIntervals
                .Where(interval => interval.StartedAtUtc <= eventTime && interval.EndedAtUtc > eventTime)
                .OrderByDescending(interval => interval.StartedAtUtc)
                .FirstOrDefault();
            if (intervalClosedByLaterEvent is not null)
            {
                intervalClosedByLaterEvent.EndedAtUtc = eventTime;
            }
        }

        if (call.TerminatedAtUtc is null && call.EstablishedAtUtc is not null)
        {
            call.Status = CallStatus.InProgress;
        }
    }

    private static void ApplyTransfer(Call call, CallTransferType transferType)
    {
        call.WasTransferred = true;
        if (TransferPriority(transferType) > TransferPriority(call.TransferType))
        {
            call.TransferType = transferType;
        }
    }

    private static int TransferPriority(CallTransferType transferType) => transferType switch
    {
        CallTransferType.Attended => 3,
        CallTransferType.Blind => 2,
        CallTransferType.Generic => 1,
        _ => 0
    };

    private static void ApplyTerminal(Call call, DateTimeOffset eventTime, CallStatus status)
    {
        call.TerminatedAtUtc = Earliest(call.TerminatedAtUtc, eventTime);
        if (!IsSpecificTerminal(call.Status) || IsSpecificTerminal(status))
        {
            call.Status = status;
        }
    }

    private static bool IsSpecificTerminal(CallStatus status) => status is
        CallStatus.Missed or
        CallStatus.Rejected or
        CallStatus.CanceledByCaller or
        CallStatus.CanceledLocally or
        CallStatus.RemoteBusy or
        CallStatus.Forwarded or
        CallStatus.Transferred;

    private static void CloseOpenHoldsAtTermination(Call call)
    {
        if (call.TerminatedAtUtc is not { } terminatedAt)
        {
            return;
        }

        foreach (var interval in call.HoldIntervals.Where(interval => interval.EndedAtUtc is null))
        {
            interval.EndedAtUtc = terminatedAt < interval.StartedAtUtc
                ? interval.StartedAtUtc
                : terminatedAt;
        }
    }

    private static bool HasOpenHold(Call call) => call.HoldIntervals.Any(interval => interval.EndedAtUtc is null);

    private static void SetDirectionIfUnknown(Call call, CallDirection direction)
    {
        if (call.Direction == CallDirection.Unknown)
        {
            call.Direction = direction;
        }
    }

    private static DateTimeOffset Earliest(DateTimeOffset? target, DateTimeOffset value) =>
        target is null || value < target.Value ? value : target.Value;

    private static DateTimeOffset Latest(DateTimeOffset? target, DateTimeOffset value) =>
        target is null || value > target.Value ? value : target.Value;

    private static CallSnapshot Capture(Call call) => new(
        call.CallId,
        call.Direction,
        call.Status,
        call.LocalExtension,
        call.RemoteExtension,
        call.DisplayedRemoteName,
        call.CallerIdRaw,
        call.LocalUriRaw,
        call.RemoteUriRaw,
        call.StartedAtUtc,
        call.EstablishedAtUtc,
        call.TerminatedAtUtc,
        call.RingDurationSeconds,
        call.ConnectedDurationSeconds,
        call.HoldDurationSeconds,
        call.TalkDurationSeconds,
        call.TotalDurationSeconds,
        call.WasTransferred,
        call.TransferType,
        call.LastEventAtUtc,
        call.CreatedAtUtc,
        string.Join('|', call.HoldIntervals
            .OrderBy(interval => interval.StartedAtUtc)
            .Select(interval => $"{interval.StartedAtUtc.UtcTicks}:{interval.EndedAtUtc?.UtcTicks}:{interval.DurationSeconds}")));

    private sealed record CallSnapshot(
        string CallId,
        CallDirection Direction,
        CallStatus Status,
        string? LocalExtension,
        string? RemoteExtension,
        string? DisplayedRemoteName,
        string? CallerIdRaw,
        string? LocalUriRaw,
        string? RemoteUriRaw,
        DateTimeOffset? StartedAtUtc,
        DateTimeOffset? EstablishedAtUtc,
        DateTimeOffset? TerminatedAtUtc,
        long RingDurationSeconds,
        long ConnectedDurationSeconds,
        long HoldDurationSeconds,
        long TalkDurationSeconds,
        long TotalDurationSeconds,
        bool WasTransferred,
        CallTransferType TransferType,
        DateTimeOffset? LastEventAtUtc,
        DateTimeOffset CreatedAtUtc,
        string HoldSignature);
}
