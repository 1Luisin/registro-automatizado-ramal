using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Services;

/// <summary>
/// Recria uma ligação a partir de sua linha do tempo sem modificar a instância de origem.
/// </summary>
public sealed class CallConsolidator
{
    private readonly CallStateMachine _stateMachine;

    public CallConsolidator(CallStateMachine? stateMachine = null)
    {
        _stateMachine = stateMachine ?? new CallStateMachine();
    }

    public Call Consolidate(CallConsolidationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CallId);
        if (request.CorrelationOccurrence < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "A ocorrência de correlação deve ser maior que zero.");
        }

        var call = request.Baseline is null
            ? CreateCall(request)
            : CloneCall(request.Baseline);

        call.Id = request.RecordId;
        call.DeviceId = request.DeviceId;
        call.CallId = request.CallId;
        call.CorrelationOccurrence = request.CorrelationOccurrence;
        call.CreatedAtUtc = request.CreatedAtUtc.ToUniversalTime();

        var orderedEvents = request.Events
            .Where(item => item.IsCallEvent)
            .Where(item => string.IsNullOrWhiteSpace(item.CallId) ||
                           string.Equals(item.CallId, request.CallId, StringComparison.Ordinal))
            .OrderBy(item => item.ReceivedAtUtc)
            .ThenBy(item => EventOrder(item.EventType));

        foreach (var telephonyEvent in orderedEvents)
        {
            _stateMachine.Apply(call, telephonyEvent);
        }

        CallDurationCalculator.UpdateStoredDurations(call, call.TerminatedAtUtc ?? call.LastEventAtUtc);
        return call;
    }

    private static Call CreateCall(CallConsolidationRequest request) => new()
    {
        Id = request.RecordId,
        DeviceId = request.DeviceId,
        CallId = request.CallId,
        CorrelationOccurrence = request.CorrelationOccurrence,
        CreatedAtUtc = request.CreatedAtUtc.ToUniversalTime(),
        UpdatedAtUtc = request.CreatedAtUtc.ToUniversalTime()
    };

    private static Call CloneCall(Call source) => new()
    {
        Id = source.Id,
        DeviceId = source.DeviceId,
        CallId = source.CallId,
        CorrelationOccurrence = source.CorrelationOccurrence,
        Direction = source.Direction,
        Status = source.Status,
        LocalExtension = source.LocalExtension,
        RemoteExtension = source.RemoteExtension,
        DisplayedRemoteName = source.DisplayedRemoteName,
        CallerIdRaw = source.CallerIdRaw,
        LocalUriRaw = source.LocalUriRaw,
        RemoteUriRaw = source.RemoteUriRaw,
        StartedAtUtc = source.StartedAtUtc,
        EstablishedAtUtc = source.EstablishedAtUtc,
        TerminatedAtUtc = source.TerminatedAtUtc,
        RingDurationSeconds = source.RingDurationSeconds,
        ConnectedDurationSeconds = source.ConnectedDurationSeconds,
        HoldDurationSeconds = source.HoldDurationSeconds,
        TalkDurationSeconds = source.TalkDurationSeconds,
        TotalDurationSeconds = source.TotalDurationSeconds,
        WasTransferred = source.WasTransferred,
        TransferType = source.TransferType,
        LastEventAtUtc = source.LastEventAtUtc,
        CreatedAtUtc = source.CreatedAtUtc,
        UpdatedAtUtc = source.UpdatedAtUtc,
        HoldIntervals = source.HoldIntervals.Select(interval => new HoldInterval
        {
            Id = interval.Id,
            CallId = interval.CallId,
            StartedAtUtc = interval.StartedAtUtc,
            EndedAtUtc = interval.EndedAtUtc,
            DurationSeconds = interval.DurationSeconds
        }).ToList()
    };

    private static int EventOrder(TelephonyEventType eventType) => eventType switch
    {
        TelephonyEventType.Incoming or TelephonyEventType.Outgoing or TelephonyEventType.ForwardIncoming => 0,
        TelephonyEventType.Established or TelephonyEventType.AnswerNewIncoming => 1,
        TelephonyEventType.Hold => 2,
        TelephonyEventType.Unhold => 3,
        TelephonyEventType.Transfer or
        TelephonyEventType.BlindTransfer or
        TelephonyEventType.AttendedTransfer or
        TelephonyEventType.TransferFailed or
        TelephonyEventType.TransferFinished => 4,
        _ => 5
    };
}
