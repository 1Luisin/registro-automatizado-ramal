namespace SCMJF.Telefonia.Core.Models;

public sealed record YealinkCommandResult(
    bool CommandSent,
    int? HttpStatusCode,
    string Message,
    TimeSpan Duration,
    bool RequiresPhysicalAuthorization = false);
