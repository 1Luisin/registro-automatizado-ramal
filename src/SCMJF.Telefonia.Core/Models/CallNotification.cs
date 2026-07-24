using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallNotification(CallNotificationKind Kind, Call Call, string? Message = null);
