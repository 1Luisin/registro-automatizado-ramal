using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Services;

public static class CallDurationCalculator
{
    public static CallDurations Calculate(Call call, DateTimeOffset? asOfUtc = null)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (call.StartedAtUtc is not { } startedAt)
        {
            return CallDurations.Zero;
        }

        var evaluationTime = call.TerminatedAtUtc ?? asOfUtc?.ToUniversalTime() ?? startedAt;
        if (evaluationTime < startedAt)
        {
            evaluationTime = startedAt;
        }

        var ringEnd = call.EstablishedAtUtc is { } establishedForRing && establishedForRing <= evaluationTime
            ? establishedForRing
            : evaluationTime;
        var ring = NonNegativeDifference(ringEnd, startedAt);

        var connected = TimeSpan.Zero;
        var hold = TimeSpan.Zero;
        if (call.EstablishedAtUtc is { } establishedAt && evaluationTime > establishedAt)
        {
            connected = evaluationTime - establishedAt;
            hold = CalculateHold(call.HoldIntervals, establishedAt, evaluationTime);
            if (hold > connected)
            {
                hold = connected;
            }
        }

        var talk = connected - hold;
        var total = NonNegativeDifference(evaluationTime, startedAt);
        return new CallDurations(ring, connected, hold, talk, total);
    }

    public static void UpdateStoredDurations(Call call, DateTimeOffset? asOfUtc = null)
    {
        var durations = Calculate(call, asOfUtc);
        call.RingDurationSeconds = ToWholeSeconds(durations.Ring);
        call.ConnectedDurationSeconds = ToWholeSeconds(durations.Connected);
        call.HoldDurationSeconds = ToWholeSeconds(durations.Hold);
        call.TalkDurationSeconds = ToWholeSeconds(durations.Talk);
        call.TotalDurationSeconds = ToWholeSeconds(durations.Total);

        foreach (var interval in call.HoldIntervals)
        {
            var end = interval.EndedAtUtc ?? call.TerminatedAtUtc ?? asOfUtc;
            interval.DurationSeconds = end is null
                ? 0
                : ToWholeSeconds(NonNegativeDifference(end.Value, interval.StartedAtUtc));
        }
    }

    private static TimeSpan CalculateHold(
        IEnumerable<HoldInterval> intervals,
        DateTimeOffset connectedStart,
        DateTimeOffset connectedEnd)
    {
        var ranges = intervals
            .Select(interval => (
                Start: interval.StartedAtUtc < connectedStart ? connectedStart : interval.StartedAtUtc,
                End: (interval.EndedAtUtc ?? connectedEnd) > connectedEnd
                    ? connectedEnd
                    : interval.EndedAtUtc ?? connectedEnd))
            .Where(range => range.End > range.Start)
            .OrderBy(range => range.Start)
            .ThenBy(range => range.End)
            .ToArray();

        if (ranges.Length == 0)
        {
            return TimeSpan.Zero;
        }

        var total = TimeSpan.Zero;
        var currentStart = ranges[0].Start;
        var currentEnd = ranges[0].End;
        foreach (var range in ranges.Skip(1))
        {
            if (range.Start <= currentEnd)
            {
                if (range.End > currentEnd)
                {
                    currentEnd = range.End;
                }

                continue;
            }

            total += currentEnd - currentStart;
            currentStart = range.Start;
            currentEnd = range.End;
        }

        return total + (currentEnd - currentStart);
    }

    private static TimeSpan NonNegativeDifference(DateTimeOffset end, DateTimeOffset start) =>
        end <= start ? TimeSpan.Zero : end - start;

    private static long ToWholeSeconds(TimeSpan duration) =>
        Math.Max(0, duration.Ticks / TimeSpan.TicksPerSecond);
}
