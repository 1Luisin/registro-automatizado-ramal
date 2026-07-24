namespace SCMJF.Telefonia.Core.Enums;

/// <summary>Eventos emitidos pelos Action URLs dos telefones Yealink.</summary>
public enum TelephonyEventType
{
    Unknown = 0,
    Incoming,
    Outgoing,
    Established,
    Terminated,
    Missed,
    Rejected,
    CancelOut,
    RemoteBusy,
    RemoteCanceled,
    Hold,
    Unhold,
    Transfer,
    BlindTransfer,
    AttendedTransfer,
    TransferFailed,
    TransferFinished,
    ForwardIncoming,
    AnswerNewIncoming,
    PhoneStarted,
    Registered,
    Unregistered,
    RegisterFailed,
    IpChanged,
    AutopFinished
}
