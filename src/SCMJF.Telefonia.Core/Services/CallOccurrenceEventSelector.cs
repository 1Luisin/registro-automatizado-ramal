using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Services;

public sealed class CallOccurrenceEventSelector
{
    private readonly CallCorrelationResolver _correlation = new();

    public IReadOnlyList<RawEvent> Select(
        Call targetCall,
        IEnumerable<Call> relatedCalls,
        IEnumerable<RawEvent> rawEvents,
        TimeSpan correlationWindow)
    {
        ArgumentNullException.ThrowIfNull(targetCall);
        ArgumentNullException.ThrowIfNull(relatedCalls);
        ArgumentNullException.ThrowIfNull(rawEvents);

        var calls = relatedCalls
            .Where(value => value.DeviceId == targetCall.DeviceId && value.CallId == targetCall.CallId)
            .ToArray();

        return rawEvents
            .Where(value => value.DeviceId == targetCall.DeviceId && value.CallId == targetCall.CallId)
            .Where(value => _correlation.Resolve(
                targetCall.DeviceId,
                targetCall.CallId,
                value.ReceivedAtUtc,
                calls,
                correlationWindow).ExistingCall?.Id == targetCall.Id)
            .OrderBy(value => value.ReceivedAtUtc)
            .ToList();
    }
}
