using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Services;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class CallCorrelationResolverTests
{
    private readonly CallCorrelationResolver _resolver = new();
    private static readonly Guid DeviceA = Guid.Parse("96d3bc7b-a334-463f-9496-afc6ecc45243");
    private static readonly Guid DeviceB = Guid.Parse("9202dd26-2638-4db1-a718-952042298c7c");
    private static readonly DateTimeOffset Start = new(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Resolve_MatchesSameDeviceAndCallIdInsideWindow()
    {
        var existing = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));

        var result = _resolver.Resolve(
            DeviceA,
            "45452",
            Start.AddHours(11),
            new[] { existing },
            TimeSpan.FromHours(12));

        Assert.False(result.IsNewOccurrence);
        Assert.Same(existing, result.ExistingCall);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_DoesNotCorrelateSameCallIdFromAnotherDevice()
    {
        var otherDeviceCall = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));

        var result = _resolver.Resolve(DeviceB, "45452", Start.AddMinutes(3), new[] { otherDeviceCall });

        Assert.True(result.IsNewOccurrence);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_ExplicitMacCorrelationNormalizesSeparators()
    {
        var existing = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));
        var candidates = new[]
        {
            new CallCorrelationCandidate("80:5e:0c:22:91:3e", existing)
        };

        var result = _resolver.Resolve(
            "805E0C22913E",
            "45452",
            Start.AddMinutes(1),
            candidates);

        Assert.Same(existing, result.ExistingCall);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_ExplicitMacDoesNotMixTwoPhonesWithSameCallId()
    {
        var phoneA = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));
        var candidates = new[]
        {
            new CallCorrelationCandidate("805E0C22913E", phoneA)
        };

        var result = _resolver.Resolve(
            "001122334455",
            "45452",
            Start.AddMinutes(1),
            candidates);

        Assert.True(result.IsNewOccurrence);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_ReusedCallIdOutsideWindowCreatesNextOccurrence()
    {
        var first = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));

        var result = _resolver.Resolve(
            DeviceA,
            "45452",
            Start.AddHours(13),
            new[] { first },
            TimeSpan.FromHours(12));

        Assert.True(result.IsNewOccurrence);
        Assert.Null(result.ExistingCall);
        Assert.Equal(2, result.Occurrence);
    }

    [Fact]
    public void Resolve_SelectsClosestOccurrenceForDelayedEvent()
    {
        var first = FinishedCall(DeviceA, "45452", 1, Start, Start.AddMinutes(2));
        var secondStart = Start.AddHours(20);
        var second = FinishedCall(DeviceA, "45452", 2, secondStart, secondStart.AddMinutes(2));

        var result = _resolver.Resolve(
            DeviceA,
            "45452",
            Start.AddMinutes(1),
            new[] { first, second },
            TimeSpan.FromHours(12));

        Assert.Same(first, result.ExistingCall);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_TreatsCallIdAsOpaqueCaseSensitiveString()
    {
        var existing = FinishedCall(DeviceA, "ABC", 1, Start, Start.AddMinutes(2));

        var result = _resolver.Resolve(DeviceA, "abc", Start.AddMinutes(1), new[] { existing });

        Assert.True(result.IsNewOccurrence);
        Assert.Equal(1, result.Occurrence);
    }

    [Fact]
    public void Resolve_RejectsNonPositiveWindow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _resolver.Resolve(DeviceA, "1", Start, Array.Empty<Call>(), TimeSpan.Zero));
    }

    private static Call FinishedCall(
        Guid deviceId,
        string callId,
        int occurrence,
        DateTimeOffset startedAt,
        DateTimeOffset terminatedAt) => new()
        {
            DeviceId = deviceId,
            CallId = callId,
            CorrelationOccurrence = occurrence,
            StartedAtUtc = startedAt,
            TerminatedAtUtc = terminatedAt,
            LastEventAtUtc = terminatedAt,
            CreatedAtUtc = startedAt,
            UpdatedAtUtc = terminatedAt
        };
}
