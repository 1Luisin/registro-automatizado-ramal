namespace SCMJF.Telefonia.Core.Enums;

public enum CallStatus
{
    Incomplete = 0,
    Ringing,
    Dialing,
    Answered,
    InProgress,
    OnHold,
    Finished,
    Missed,
    Rejected,
    CanceledByCaller,
    CanceledLocally,
    RemoteBusy,
    Forwarded,
    Transferred,
    TransferFailed,
    Error
}
