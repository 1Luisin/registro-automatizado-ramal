using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class IncomingCallPopupPolicyTests
{
    [Theory]
    [InlineData(CallDirection.Incoming, true, false, true)]
    [InlineData(CallDirection.Incoming, false, true, true)]
    [InlineData(CallDirection.Incoming, false, false, false)]
    [InlineData(CallDirection.Unknown, true, false, false)]
    [InlineData(CallDirection.Outgoing, true, false, false)]
    public void ActiveUpdateOpensPopupOnlyForConnectedIncomingCall(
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
}
