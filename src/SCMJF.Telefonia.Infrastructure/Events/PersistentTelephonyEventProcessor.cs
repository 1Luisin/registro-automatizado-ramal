using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Parsing;
using SCMJF.Telefonia.Core.Services;
using SCMJF.Telefonia.Core.Utilities;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Events;

public sealed class PersistentTelephonyEventProcessor(
    IDeviceRepository devices,
    ICallRepository calls,
    ICallNotificationPublisher publisher,
    ISettingsStore settings,
    TimeProvider timeProvider,
    ILogger<PersistentTelephonyEventProcessor> logger) : ITelephonyEventProcessor
{
    private readonly ConcurrentDictionary<string, CorrelationGate> _correlationLocks = new(StringComparer.Ordinal);
    private readonly TelephonyEventParser _parser = new();
    private readonly CallCorrelationResolver _correlation = new();
    private readonly CallStateMachine _stateMachine = new();

    internal int ActiveCorrelationGateCount => _correlationLocks.Count;

    public async Task<CallProcessingResult> ProcessAsync(RawEvent rawEvent, CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = Parse(rawEvent);
            var device = await ResolveDeviceAsync(rawEvent.DeviceId, parsed, cancellationToken).ConfigureAwait(false);
            if (device is null)
            {
                return new CallProcessingResult(false, null, "Nenhum telefone cadastrado corresponde ao evento recebido.");
            }

            if (!SimulationCallIds.IsSimulation(parsed.CallId))
            {
                await UpdateDeviceAsync(device, parsed, cancellationToken).ConfigureAwait(false);
            }
            if (!parsed.IsCallEvent)
            {
                return new CallProcessingResult(true, null);
            }

            if (string.IsNullOrWhiteSpace(parsed.CallId))
            {
                logger.LogWarning("Evento de chamada {EventType} sem call_id foi preservado, mas não consolidado", parsed.EventType);
                return new CallProcessingResult(true, null);
            }

            var key = $"{device.Id:N}:{parsed.CallId}";
            var gate = await AcquireCorrelationGateAsync(key, cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await calls.FindByCorrelationAsync(device.Id, parsed.CallId, cancellationToken).ConfigureAwait(false);
                var correlation = _correlation.Resolve(
                    device.Id,
                    parsed.CallId,
                    parsed.ReceivedAtUtc,
                    existing,
                    TimeSpan.FromHours(settings.Current.CorrelationWindowHours));

                var call = correlation.ExistingCall ?? new Call
                {
                    Id = Guid.NewGuid(),
                    DeviceId = device.Id,
                    CallId = parsed.CallId,
                    CorrelationOccurrence = correlation.Occurrence,
                    CreatedAtUtc = parsed.ReceivedAtUtc,
                    UpdatedAtUtc = parsed.ReceivedAtUtc
                };

                var transition = _stateMachine.Apply(call, parsed);
                if (correlation.IsNewOccurrence)
                {
                    await calls.AddAsync(call, cancellationToken).ConfigureAwait(false);
                }
                else if (transition.Changed)
                {
                    await calls.UpdateAsync(call, cancellationToken).ConfigureAwait(false);
                }

                await PublishAsync(call, parsed, cancellationToken).ConfigureAwait(false);
                logger.LogInformation(
                    "Evento {EventType} correlacionado à chamada {CallRecordId}, ocorrência {Occurrence}",
                    parsed.EventType, call.Id, call.CorrelationOccurrence);
                return new CallProcessingResult(true, call);
            }
            finally
            {
                ReleaseCorrelationGate(key, gate, releaseSemaphore: true);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var safeError = SensitiveDataSanitizer.SanitizeException(exception);
            logger.LogError("Falha sanitizada no processamento do evento {RawEventId}: {Error}", rawEvent.Id, safeError);
            return new CallProcessingResult(false, null, safeError);
        }
    }

    private ParsedTelephonyEvent Parse(RawEvent rawEvent)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, string[]>>(rawEvent.ParametersJson)
                     ?? new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        return _parser.Parse(
            values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value.LastOrDefault())),
            rawEvent.ReceivedAtUtc,
            rawEvent.RemoteIp,
            rawEvent.QueryString);
    }

    private async Task<Device?> ResolveDeviceAsync(Guid? deviceId, ParsedTelephonyEvent parsed, CancellationToken cancellationToken)
    {
        var enabled = await devices.ListEnabledAsync(cancellationToken).ConfigureAwait(false);
        if (deviceId is { } knownId)
        {
            var known = enabled.FirstOrDefault(device => device.Id == knownId);
            return known is not null && DeviceEventSourceMatcher.MatchesTrustedIdentity(
                known,
                parsed.RemoteIp,
                parsed.MacAddress)
                ? known
                : null;
        }

        return DeviceEventSourceMatcher.Resolve(enabled, parsed.RemoteIp, parsed.MacAddress);
    }

    private async Task UpdateDeviceAsync(Device device, ParsedTelephonyEvent parsed, CancellationToken cancellationToken)
    {
        device.LastSeenUtc = parsed.ReceivedAtUtc;
        if (!string.IsNullOrWhiteSpace(parsed.Model)) device.Model = parsed.Model;
        if (!string.IsNullOrWhiteSpace(parsed.Firmware)) device.Firmware = parsed.Firmware;
        if (!string.IsNullOrWhiteSpace(parsed.LocalExtension)) device.LocalExtension = parsed.LocalExtension;
        device.RegistrationStatus = parsed.EventType switch
        {
            TelephonyEventType.Registered => DeviceRegistrationStatus.Registered,
            TelephonyEventType.Unregistered => DeviceRegistrationStatus.Unregistered,
            TelephonyEventType.RegisterFailed => DeviceRegistrationStatus.RegistrationFailed,
            _ => device.RegistrationStatus
        };
        device.UpdatedAtUtc = timeProvider.GetUtcNow();
        await devices.UpdateTelemetryAsync(
            new DeviceTelemetryUpdate(
                device.Id,
                parsed.ReceivedAtUtc,
                parsed.Model,
                parsed.Firmware,
                parsed.LocalExtension,
                device.RegistrationStatus,
                device.UpdatedAtUtc),
            cancellationToken).ConfigureAwait(false);
    }

    private ValueTask PublishAsync(Call call, ParsedTelephonyEvent parsed, CancellationToken cancellationToken)
    {
        var terminal = call.Status is CallStatus.Finished or CallStatus.Missed or CallStatus.Rejected or
            CallStatus.CanceledByCaller or CallStatus.CanceledLocally or CallStatus.RemoteBusy or
            CallStatus.Transferred;
        var kind = terminal
            ? CallNotificationKind.Ended
            : parsed.EventType is TelephonyEventType.Incoming or TelephonyEventType.AnswerNewIncoming
                ? CallNotificationKind.Incoming
                : CallNotificationKind.Updated;
        return publisher.PublishAsync(new CallNotification(kind, call), cancellationToken);
    }

    private async ValueTask<CorrelationGate> AcquireCorrelationGateAsync(
        string key,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var gate = _correlationLocks.GetOrAdd(key, static _ => new CorrelationGate());
            lock (gate)
            {
                if (gate.IsRemoved)
                {
                    continue;
                }

                gate.ReferenceCount++;
            }

            try
            {
                await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                return gate;
            }
            catch
            {
                ReleaseCorrelationGate(key, gate, releaseSemaphore: false);
                throw;
            }
        }
    }

    private void ReleaseCorrelationGate(string key, CorrelationGate gate, bool releaseSemaphore)
    {
        if (releaseSemaphore)
        {
            gate.Semaphore.Release();
        }

        var dispose = false;
        lock (gate)
        {
            gate.ReferenceCount--;
            if (gate.ReferenceCount == 0)
            {
                gate.IsRemoved = true;
                _correlationLocks.TryRemove(new KeyValuePair<string, CorrelationGate>(key, gate));
                dispose = true;
            }
        }

        if (dispose)
        {
            gate.Semaphore.Dispose();
        }
    }

    private sealed class CorrelationGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int ReferenceCount { get; set; }
        public bool IsRemoved { get; set; }
    }
}
