namespace SCMJF.Telefonia.App.Services;

public static class IncomingCallPopupPolicy
{
    public static bool ShouldOpenForActiveUpdate(ActiveCallItem call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return call.CanAnswer || call.CanReject || call.CanEnd || call.CanHold || call.CanResume;
    }
}
