using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallCorrelationResult(Call? ExistingCall, int Occurrence)
{
    public bool IsNewOccurrence => ExistingCall is null;
}
