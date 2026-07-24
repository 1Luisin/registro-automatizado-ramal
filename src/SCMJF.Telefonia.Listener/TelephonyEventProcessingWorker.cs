using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SCMJF.Telefonia.Listener;

internal sealed partial class TelephonyEventProcessingWorker(
    IIncomingEventChannel queue,
    IIncomingEventProcessor processor,
    IIncomingEventStore store,
    IEnumerable<IIncomingEventRecoverySource> recoverySources,
    TimeProvider timeProvider,
    ILogger<TelephonyEventProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var recoverySource in recoverySources)
        {
            await foreach (var pendingEvent in recoverySource.ReadPendingAsync(stoppingToken))
            {
                await ProcessOneAsync(pendingEvent, stoppingToken);
            }
        }

        await foreach (var incomingEvent in queue.ReadAllAsync(stoppingToken))
        {
            await ProcessOneAsync(incomingEvent, stoppingToken);
        }
    }

    private async Task ProcessOneAsync(IncomingTelephonyEvent incomingEvent, CancellationToken stoppingToken)
    {
        try
        {
            await processor.ProcessAsync(incomingEvent, stoppingToken);
            await store.MarkProcessedAsync(
                incomingEvent.Id,
                timeProvider.GetUtcNow(),
                stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogProcessingFailure(logger, incomingEvent.Id, exception.GetType().Name);

            await TryMarkFailedAsync(incomingEvent.Id, exception.GetType().Name, stoppingToken);
        }
    }

    private async ValueTask TryMarkFailedAsync(
        Guid incomingEventId,
        string failureCode,
        CancellationToken cancellationToken)
    {
        try
        {
            await store.MarkFailedAsync(
                incomingEventId,
                timeProvider.GetUtcNow(),
                failureCode,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is shutting down.
        }
        catch (Exception exception)
        {
            LogStatusUpdateFailure(logger, incomingEventId, exception.GetType().Name);
        }
    }

    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Error,
        Message = "Falha ao processar o evento {IncomingEventId}. Tipo da falha: {ExceptionType}")]
    private static partial void LogProcessingFailure(
        ILogger logger,
        Guid incomingEventId,
        string exceptionType);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Error,
        Message = "Falha ao atualizar o estado do evento {IncomingEventId}. Tipo da falha: {ExceptionType}")]
    private static partial void LogStatusUpdateFailure(
        ILogger logger,
        Guid incomingEventId,
        string exceptionType);
}
