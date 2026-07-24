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
}
