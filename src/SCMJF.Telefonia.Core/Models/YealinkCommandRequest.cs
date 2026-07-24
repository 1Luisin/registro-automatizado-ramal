using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed record YealinkCommandRequest(
    Guid DeviceId,
    Guid? CallId,
    YealinkCommandType CommandType,
    string CommandValue);
