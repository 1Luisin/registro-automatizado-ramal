using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface IYealinkCommandService
{
    Task<YealinkCommandResult> SendAsync(
        YealinkCommandRequest request,
        CancellationToken cancellationToken = default);
}
