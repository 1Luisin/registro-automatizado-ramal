using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Services;

public sealed class CallCorrelationResolver
{
    public static readonly TimeSpan DefaultCorrelationWindow = TimeSpan.FromHours(12);

    public CallCorrelationResult Resolve(
        Guid deviceId,
        string callId,
        DateTimeOffset eventTimeUtc,
        IEnumerable<Call> existingCalls,
        TimeSpan? correlationWindow = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callId);
        ArgumentNullException.ThrowIfNull(existingCalls);
        var window = correlationWindow ?? DefaultCorrelationWindow;
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(correlationWindow),
                "A janela de correlação deve ser positiva.");
        }

        var eventTime = eventTimeUtc.ToUniversalTime();
        var matchingCalls = existingCalls
            .Where(call => call.DeviceId == deviceId)
            .Where(call => string.Equals(call.CallId, callId, StringComparison.Ordinal))
            .ToArray();

        return ResolveMatching(matchingCalls, eventTime, window);
    }

    public CallCorrelationResult Resolve(
        string deviceMacAddress,
        string callId,
        DateTimeOffset eventTimeUtc,
        IEnumerable<CallCorrelationCandidate> existingCalls,
        TimeSpan? correlationWindow = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callId);
        ArgumentNullException.ThrowIfNull(existingCalls);
        var normalizedMac = MacAddressNormalizer.Normalize(deviceMacAddress);
        var window = correlationWindow ?? DefaultCorrelationWindow;
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(correlationWindow),
                "A janela de correlação deve ser positiva.");
        }

        var matchingCalls = existingCalls
            .Where(candidate => string.Equals(
                MacAddressNormalizer.NormalizeOrOriginal(candidate.DeviceMacAddress),
                normalizedMac,
                StringComparison.Ordinal))
            .Select(candidate => candidate.Call)
            .Where(call => string.Equals(call.CallId, callId, StringComparison.Ordinal))
            .ToArray();

        return ResolveMatching(matchingCalls, eventTimeUtc.ToUniversalTime(), window);
    }

    private static CallCorrelationResult ResolveMatching(
        Call[] matchingCalls,
        DateTimeOffset eventTime,
        TimeSpan window)
    {
        var selected = matchingCalls
            .Select(call => new
            {
                Call = call,
                Distance = DistanceFromCall(call, eventTime),
                IsInWindow = IsInCorrelationWindow(call, eventTime, window)
            })
            .Where(item => item.IsInWindow)
            .OrderBy(item => item.Distance)
            .ThenByDescending(item => item.Call.CorrelationOccurrence)
            .Select(item => item.Call)
            .FirstOrDefault();

        if (selected is not null)
        {
            return new CallCorrelationResult(selected, selected.CorrelationOccurrence);
        }

        var nextOccurrence = matchingCalls.Length == 0
            ? 1
            : matchingCalls.Max(call => call.CorrelationOccurrence) + 1;
        return new CallCorrelationResult(null, nextOccurrence);
    }

    private static bool IsInCorrelationWindow(Call call, DateTimeOffset eventTime, TimeSpan window)
    {
        var start = call.StartedAtUtc ?? call.CreatedAtUtc;
        var end = call.TerminatedAtUtc ?? call.LastEventAtUtc ?? call.UpdatedAtUtc;
        return eventTime >= start - window && eventTime <= end + window;
    }

    private static TimeSpan DistanceFromCall(Call call, DateTimeOffset eventTime)
    {
        var start = call.StartedAtUtc ?? call.CreatedAtUtc;
        var end = call.TerminatedAtUtc ?? call.LastEventAtUtc ?? call.UpdatedAtUtc;
        if (eventTime < start)
        {
            return start - eventTime;
        }

        return eventTime > end ? eventTime - end : TimeSpan.Zero;
    }
}
