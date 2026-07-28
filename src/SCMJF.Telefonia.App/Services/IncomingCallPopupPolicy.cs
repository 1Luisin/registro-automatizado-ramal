using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Services;

public static class IncomingCallPopupPolicy
{
    public static bool ShouldOpenForActiveUpdate(ActiveCallItem call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return call.DirectionKind == CallDirection.Incoming && (call.CanHold || call.CanResume);
    }
}
