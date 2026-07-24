using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ITelephonyEventProcessor
{
    Task<CallProcessingResult> ProcessAsync(
        RawEvent rawEvent,
        CancellationToken cancellationToken = default);
}
