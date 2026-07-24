using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallStateTransitionResult(
    bool Changed,
    CallStatus PreviousStatus,
    CallStatus CurrentStatus,
    TelephonyEventType EventType);
