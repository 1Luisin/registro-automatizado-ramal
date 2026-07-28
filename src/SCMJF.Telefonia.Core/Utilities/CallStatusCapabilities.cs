using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Utilities;

public static class CallStatusCapabilities
{
    public static bool CanEnd(this CallStatus status) => status is
        CallStatus.Dialing or
        CallStatus.Answered or
        CallStatus.InProgress or
        CallStatus.OnHold;

    public static bool CanHold(this CallStatus status) => status is
        CallStatus.Answered or
        CallStatus.InProgress;

    public static bool CanResume(this CallStatus status) => status == CallStatus.OnHold;
}
