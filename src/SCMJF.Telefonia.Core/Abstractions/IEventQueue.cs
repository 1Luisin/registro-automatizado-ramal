namespace SCMJF.Telefonia.Core.Abstractions;

public interface IEventQueue
{
    ValueTask EnqueueAsync(Guid rawEventId, CancellationToken cancellationToken = default);
}
