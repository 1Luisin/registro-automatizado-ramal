using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Services;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class CallDurationCalculatorTests
{
    private static readonly DateTimeOffset Start = new(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Calculate_NeverReturnsNegativeDurations()
    {
        var call = new Call
        {
            StartedAtUtc = Start,
            EstablishedAtUtc = Start.AddSeconds(-5),
            TerminatedAtUtc = Start.AddSeconds(-1),
            HoldIntervals = new List<HoldInterval>
            {
                new() { StartedAtUtc = Start.AddSeconds(3), EndedAtUtc = Start.AddSeconds(1) }
            }
        };

        var result = CallDurationCalculator.Calculate(call);

        Assert.Equal(TimeSpan.Zero, result.Ring);
        Assert.Equal(TimeSpan.FromSeconds(5), result.Connected);
        Assert.Equal(TimeSpan.Zero, result.Hold);
        Assert.Equal(TimeSpan.FromSeconds(5), result.Talk);
        Assert.Equal(TimeSpan.Zero, result.Total);
    }

    [Fact]
    public void Calculate_MergesOverlappingHoldIntervalsInsteadOfDoubleCounting()
    {
        var call = new Call
        {
            StartedAtUtc = Start,
            EstablishedAtUtc = Start,
            TerminatedAtUtc = Start.AddSeconds(20),
            HoldIntervals = new List<HoldInterval>
            {
                new() { StartedAtUtc = Start.AddSeconds(5), EndedAtUtc = Start.AddSeconds(12) },
                new() { StartedAtUtc = Start.AddSeconds(10), EndedAtUtc = Start.AddSeconds(15) }
            }
        };

        var result = CallDurationCalculator.Calculate(call);

        Assert.Equal(TimeSpan.FromSeconds(10), result.Hold);
        Assert.Equal(TimeSpan.FromSeconds(10), result.Talk);
    }

    [Fact]
    public void Calculate_UnansweredCallHasZeroConnectedAndTalkTime()
    {
        var call = new Call
        {
            StartedAtUtc = Start,
            TerminatedAtUtc = Start.AddSeconds(12)
        };

        var result = CallDurationCalculator.Calculate(call);

        Assert.Equal(TimeSpan.FromSeconds(12), result.Ring);
        Assert.Equal(TimeSpan.Zero, result.Connected);
        Assert.Equal(TimeSpan.Zero, result.Talk);
        Assert.Equal(TimeSpan.FromSeconds(12), result.Total);
    }

    [Fact]
    public void Calculate_EstablishmentAfterTerminationIsClippedToTotalDuration()
    {
        var call = new Call
        {
            StartedAtUtc = Start,
            EstablishedAtUtc = Start.AddSeconds(20),
            TerminatedAtUtc = Start.AddSeconds(10)
        };

        var result = CallDurationCalculator.Calculate(call);

        Assert.Equal(TimeSpan.FromSeconds(10), result.Ring);
        Assert.Equal(TimeSpan.Zero, result.Connected);
        Assert.Equal(TimeSpan.FromSeconds(10), result.Total);
    }

    [Theory]
    [InlineData(6, "00:00:06")]
    [InlineData(342, "00:05:42")]
    [InlineData(4329, "01:12:09")]
    [InlineData(90061, "25:01:01")]
    [InlineData(-1, "00:00:00")]
    public void DurationFormatter_UsesUnboundedHours(long seconds, string expected)
    {
        Assert.Equal(expected, DurationFormatter.FormatSeconds(seconds));
    }
}
