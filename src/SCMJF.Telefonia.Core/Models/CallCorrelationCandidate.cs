using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallCorrelationCandidate(string DeviceMacAddress, Call Call);
