using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class IncomingCallPopupPolicyTests
{
    [Theory]
    [InlineData(CallDirection.Incoming, true, false, true)]
    [InlineData(CallDirection.Incoming, false, true, true)]
    [InlineData(CallDirection.Incoming, false, false, false)]
    [InlineData(CallDirection.Unknown, true, false, true)]
    [InlineData(CallDirection.Outgoing, true, false, true)]
    public void ActiveUpdateOpensPopupForEveryControllableCall(
        CallDirection direction,
        bool canHold,
        bool canResume,
        bool expected)
    {
        var call = TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: canHold || canResume,
            status: canResume ? "Em espera" : "Em andamento",
            canHold: canHold,
            canResume: canResume,
            directionKind: direction);

        Assert.Equal(expected, IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call));
    }

    [Fact]
    public void OutgoingDialingCallOpensPopupBeforeItIsConnected()
    {
        var call = TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Discando",
            directionKind: CallDirection.Outgoing);

        Assert.True(IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call));
    }

    [Fact]
    public void IncomingRingingCallCanBeRecoveredByReconciliation()
    {
        var call = TestModels.ActiveCall(
            canAnswer: true,
            canReject: true,
            canEnd: false,
            status: "Tocando",
            directionKind: CallDirection.Incoming);

        Assert.True(IncomingCallPopupPolicy.ShouldOpenForActiveUpdate(call));
    }
}
