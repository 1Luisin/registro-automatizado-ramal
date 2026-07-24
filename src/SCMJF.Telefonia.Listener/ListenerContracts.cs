namespace SCMJF.Telefonia.Listener;

/// <summary>
/// Persistence boundary implemented by Infrastructure. SaveReceivedAsync must durably store
/// the raw event before it returns.
/// </summary>
public interface IIncomingEventStore
{
    ValueTask SaveReceivedAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken);

    ValueTask MarkProcessedAsync(
        Guid incomingEventId,
        DateTimeOffset processedAtUtc,
        CancellationToken cancellationToken);

    ValueTask MarkFailedAsync(
        Guid incomingEventId,
        DateTimeOffset processedAtUtc,
        string failureCode,
        CancellationToken cancellationToken);
}

/// <summary>
/// Consolidation boundary normally adapted to the Core call state machine.
/// </summary>
public interface IIncomingEventProcessor
{
    ValueTask ProcessAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken);
}

/// <summary>
/// Optional durable source used to resume events saved before an unexpected shutdown.
/// </summary>
public interface IIncomingEventRecoverySource
{
    IAsyncEnumerable<IncomingTelephonyEvent> ReadPendingAsync(CancellationToken cancellationToken);
}

public interface IIncomingEventChannel
{
    ValueTask EnqueueAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken);

    IAsyncEnumerable<IncomingTelephonyEvent> ReadAllAsync(CancellationToken cancellationToken);
}
