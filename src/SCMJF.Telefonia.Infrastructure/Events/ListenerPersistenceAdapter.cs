using System.Text.Json;
using System.Runtime.CompilerServices;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Parsing;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.Infrastructure.Events;

public sealed class ListenerPersistenceAdapter(
    IRawEventRepository rawEvents,
    IDeviceRepository devices) : IIncomingEventStore, IIncomingEventRecoverySource
{
    public async ValueTask SaveReceivedAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
    {
        var device = await ResolveDeviceAsync(incomingEvent, cancellationToken).ConfigureAwait(false);
        var rawEvent = new RawEvent
        {
            Id = incomingEvent.Id,
            DeviceId = device?.Id,
            EventType = TelephonyEventParser.ParseEventType(incomingEvent.RawEventName),
            RawEventName = incomingEvent.RawEventName,
            CallId = incomingEvent.CallId,
            RemoteIp = incomingEvent.RemoteIp,
            QueryString = incomingEvent.QueryString,
            ParametersJson = JsonSerializer.Serialize(incomingEvent.Parameters),
            ReceivedAtUtc = incomingEvent.ReceivedAtUtc,
            ProcessingStatus = RawEventProcessingStatus.Pending
        };
        await rawEvents.AddAsync(rawEvent, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask MarkProcessedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, CancellationToken cancellationToken)
        => new(rawEvents.MarkProcessedAsync(incomingEventId, processedAtUtc, RawEventProcessingStatus.Processed, null, cancellationToken));

    public ValueTask MarkFailedAsync(Guid incomingEventId, DateTimeOffset processedAtUtc, string failureCode, CancellationToken cancellationToken)
        => new(rawEvents.MarkProcessedAsync(incomingEventId, processedAtUtc, RawEventProcessingStatus.Failed, failureCode, cancellationToken));

    public async IAsyncEnumerable<IncomingTelephonyEvent> ReadPendingAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pending = await rawEvents.ListPendingAsync(10_000, cancellationToken).ConfigureAwait(false);
        foreach (var rawEvent in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = JsonSerializer.Deserialize<Dictionary<string, string[]>>(rawEvent.ParametersJson)
                         ?? new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var parameters = values.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value,
                StringComparer.OrdinalIgnoreCase);
            yield return new IncomingTelephonyEvent
            {
                Id = rawEvent.Id,
                ReceivedAtUtc = rawEvent.ReceivedAtUtc,
                RemoteIp = rawEvent.RemoteIp ?? "unknown",
                RawEventName = rawEvent.RawEventName,
                EventName = TelephonyEventNames.Normalize(rawEvent.RawEventName),
                IsKnownEvent = TelephonyEventNames.IsKnown(rawEvent.RawEventName),
                CallId = rawEvent.CallId,
                QueryString = rawEvent.QueryString,
                Parameters = parameters,
                AdditionalParameters = new Dictionary<string, IReadOnlyList<string>>()
            };
        }
    }

    private async Task<Device?> ResolveDeviceAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
    {
        var enabled = await devices.ListEnabledAsync(cancellationToken).ConfigureAwait(false);
        return DeviceEventSourceMatcher.Resolve(
            enabled,
            incomingEvent.RemoteIp,
            incomingEvent.MacAddress);
    }
}

public sealed class ListenerEventProcessorAdapter(
    IRawEventRepository rawEvents,
    ITelephonyEventProcessor processor) : IIncomingEventProcessor
{
    public async ValueTask ProcessAsync(IncomingTelephonyEvent incomingEvent, CancellationToken cancellationToken)
    {
        var rawEvent = await rawEvents.GetByIdAsync(incomingEvent.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("O evento bruto não foi encontrado para processamento.");
        var result = await processor.ProcessAsync(rawEvent, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(result.Error ?? "Falha ao consolidar o evento.");
        }
    }
}
