using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Core.Models;

public sealed record CallProcessingResult(bool Succeeded, Call? Call, string? Error = null);
