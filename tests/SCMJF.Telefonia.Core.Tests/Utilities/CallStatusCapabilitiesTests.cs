using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Tests.Utilities;

public sealed class CallStatusCapabilitiesTests
{
    [Theory]
    [InlineData(CallStatus.Dialing)]
    [InlineData(CallStatus.Answered)]
    [InlineData(CallStatus.InProgress)]
    [InlineData(CallStatus.OnHold)]
    public void CanEndReturnsTrueForControllableCalls(CallStatus status)
        => Assert.True(status.CanEnd());

    [Theory]
    [InlineData(CallStatus.Ringing)]
    [InlineData(CallStatus.Finished)]
    [InlineData(CallStatus.Transferred)]
    public void CanEndReturnsFalseForNonControllableCalls(CallStatus status)
        => Assert.False(status.CanEnd());

    [Theory]
    [InlineData(CallStatus.Answered)]
    [InlineData(CallStatus.InProgress)]
    public void CanHoldReturnsTrueOnlyForConnectedCalls(CallStatus status)
    {
        Assert.True(status.CanHold());
        Assert.False(status.CanResume());
    }

    [Theory]
    [InlineData(CallStatus.Incomplete)]
    [InlineData(CallStatus.Ringing)]
    [InlineData(CallStatus.Dialing)]
    [InlineData(CallStatus.OnHold)]
    [InlineData(CallStatus.Finished)]
    [InlineData(CallStatus.Missed)]
    [InlineData(CallStatus.Rejected)]
    public void CanHoldReturnsFalseForNonConnectedOrHeldCalls(CallStatus status)
        => Assert.False(status.CanHold());

    [Fact]
    public void CanResumeReturnsTrueOnlyForHeldCall()
    {
        Assert.True(CallStatus.OnHold.CanResume());
        Assert.False(CallStatus.Answered.CanResume());
        Assert.False(CallStatus.InProgress.CanResume());
        Assert.False(CallStatus.Finished.CanResume());
    }
}
