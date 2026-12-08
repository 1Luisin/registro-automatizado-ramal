using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Parsing;
using SCMJF.Telefonia.Core.Services;
using SCMJF.Telefonia.Core.Utilities;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;
using SCMJF.Telefonia.Infrastructure.Oracle;
using SCMJF.Telefonia.Infrastructure.Security;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.Services;

public sealed class TelefoniaFacade : ITelefoniaFacade, IDisposable
{
    private const string ListenerTokenKey = "listener/token";
    private static readonly TimeZoneInfo DisplayTimeZone = ResolveTimeZone();
    private readonly IDbContextFactory<TelefoniaDbContext> _dbFactory;
    private readonly IDeviceRepository _devices;
    private readonly IContactRepository _contacts;
    private readonly IYealinkCredentialStore _credentialStore;
    private readonly IYealinkCommandService _commands;
    private readonly ISettingsStore _settings;
    private readonly ISecretStore _secrets;
    private readonly IIncomingEventStore _eventStore;
    private readonly IIncomingEventChannel _eventQueue;
    private readonly CallNotificationHub _notifications;
    private readonly ITelephonyListenerControl _listenerControl;
    private readonly ListenerConfigurationCoordinator _listenerConfiguration;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TelefoniaFacade> _logger;
    private readonly IOracleCatalogReader _oracleCatalogReader;
    private readonly IOracleServiceOrderSynchronizer _oracleServiceOrderSynchronizer;
    private readonly CallOccurrenceEventSelector _occurrenceEventSelector = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _deviceCommandGates = new();
    private readonly Channel<CallNotification> _notificationChannel = Channel.CreateUnbounded<CallNotification>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    private readonly CancellationTokenSource _notificationCancellation = new();
    private readonly Task _notificationPump;
    private string? _simulationCallId;
    private int _disposed;

    public TelefoniaFacade(
        IDbContextFactory<TelefoniaDbContext> dbFactory,
        IDeviceRepository devices,
        IContactRepository contacts,
        IYealinkCredentialStore credentialStore,
        IYealinkCommandService commands,
        ISettingsStore settings,
        ISecretStore secrets,
        IIncomingEventStore eventStore,
        IIncomingEventChannel eventQueue,
        CallNotificationHub notifications,
        ITelephonyListenerControl listenerControl,
        ListenerConfigurationCoordinator listenerConfiguration,
        IOracleCatalogReader oracleCatalogReader,
        IOracleServiceOrderSynchronizer oracleServiceOrderSynchronizer,
        TimeProvider timeProvider,
        ILogger<TelefoniaFacade> logger)
    {
        _dbFactory = dbFactory;
        _devices = devices;
        _contacts = contacts;
        _credentialStore = credentialStore;
        _commands = commands;
        _settings = settings;
        _secrets = secrets;
        _eventStore = eventStore;
        _eventQueue = eventQueue;
        _notifications = notifications;
        _listenerControl = listenerControl;
        _listenerConfiguration = listenerConfiguration;
        _oracleCatalogReader = oracleCatalogReader;
        _oracleServiceOrderSynchronizer = oracleServiceOrderSynchronizer;
        _timeProvider = timeProvider;
        _logger = logger;
        notifications.NotificationPublished += OnNotificationPublished;
        _notificationPump = ProcessNotificationsAsync(_notificationCancellation.Token);
    }

    public event EventHandler<ActiveCallItem>? IncomingCall;
    public event EventHandler<ActiveCallItem>? ActiveCallChanged;
    public event EventHandler<Guid>? CallEnded;
    public event EventHandler<PostCallContext>? PostCallRequired;

    public async Task<DashboardSnapshot> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        var todayLocal = TimeZoneInfo.ConvertTime(now, DisplayTimeZone).Date;
        var todayUtc = LocalToUtc(todayLocal);
        var activeStatuses = ActiveStatuses;
        var onlineCutoff = now.AddMinutes(-5);
        var online = await db.Devices.AsNoTracking().CountAsync(
            device => device.IsEnabled && device.LastSeenUtc >= onlineCutoff, cancellationToken);
        var realCalls = db.Calls.AsNoTracking()
            .Where(call => !call.CallId.StartsWith(SimulationCallIds.Prefix));
        var active = await realCalls.CountAsync(call => activeStatuses.Contains(call.Status), cancellationToken);
        var incoming = await realCalls.CountAsync(
            call => call.StartedAtUtc >= todayUtc && call.Direction == CallDirection.Incoming, cancellationToken);
        var outgoing = await realCalls.CountAsync(
            call => call.StartedAtUtc >= todayUtc && call.Direction == CallDirection.Outgoing, cancellationToken);
        var missed = await realCalls.CountAsync(
            call => call.StartedAtUtc >= todayUtc && call.Status == CallStatus.Missed, cancellationToken);
        var answeredRings = await realCalls
            .Where(call => call.StartedAtUtc >= todayUtc && call.EstablishedAtUtc != null && call.Direction == CallDirection.Incoming)
            .Select(call => call.RingDurationSeconds)
            .ToListAsync(cancellationToken);
        var recent = await QueryCallItems(
            db,
            realCalls.OrderByDescending(call => call.StartedAtUtc).Take(12),
            cancellationToken);

        return new DashboardSnapshot(
            _listenerControl.IsRunning,
            _settings.Current.GetPublicBaseUri().ToString(),
            online,
            active,
            incoming,
            outgoing,
            missed,
            answeredRings.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(answeredRings.Average()),
            recent);
    }

    public async Task<CallSearchResult> SearchCallsAsync(CallSearchFilter filter, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var query = from call in db.Calls.AsNoTracking()
                    join device in db.Devices.AsNoTracking() on call.DeviceId equals device.Id
                    let contactName = db.Contacts.AsNoTracking()
                        .Where(contact => contact.IsActive && contact.Extension == call.RemoteExtension)
                        .OrderByDescending(contact => contact.UpdatedAtUtc)
                        .Select(contact => contact.Name)
                        .FirstOrDefault()
                    select new { Call = call, Device = device, ContactName = contactName };

        if (filter.From is { } from) query = query.Where(row => row.Call.StartedAtUtc >= LocalToUtc(from));
        if (filter.To is { } to) query = query.Where(row => row.Call.StartedAtUtc <= LocalToUtc(to));
        if (!string.IsNullOrWhiteSpace(filter.Name))
        {
            var pattern = $"%{filter.Name.Trim()}%";
            query = query.Where(row =>
                (row.ContactName != null && EF.Functions.Like(row.ContactName, pattern)) ||
                (row.Call.DisplayedRemoteName != null && EF.Functions.Like(row.Call.DisplayedRemoteName, pattern)));
        }
        if (!string.IsNullOrWhiteSpace(filter.Extension))
        {
            var pattern = $"%{filter.Extension.Trim()}%";
            query = query.Where(row =>
                (row.Call.RemoteExtension != null && EF.Functions.Like(row.Call.RemoteExtension, pattern)) ||
                (row.Call.LocalExtension != null && EF.Functions.Like(row.Call.LocalExtension, pattern)));
        }
        if (TryParseDirection(filter.Direction, out var direction)) query = query.Where(row => row.Call.Direction == direction);
        if (TryParseStatus(filter.Status, out var status)) query = query.Where(row => row.Call.Status == status);
        if (filter.DeviceId is { } deviceId) query = query.Where(row => row.Call.DeviceId == deviceId);
        if (filter.MissedOnly) query = query.Where(row => row.Call.Status == CallStatus.Missed);
        if (filter.TransferredOnly) query = query.Where(row => row.Call.WasTransferred);

        var total = await query.CountAsync(cancellationToken);
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100_000);
        var rows = await query.OrderByDescending(row => row.Call.StartedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = rows.Select(row => MapCall(row.Call, row.Device.Name, row.ContactName)).ToList();
        return new CallSearchResult(items, total);
    }

    public async Task<CallDetailsModel?> GetCallDetailsAsync(Guid callId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var call = await db.Calls.AsNoTracking().Include(value => value.HoldIntervals)
            .SingleOrDefaultAsync(value => value.Id == callId, cancellationToken);
        if (call is null) return null;
        var device = await db.Devices.AsNoTracking().SingleAsync(value => value.Id == call.DeviceId, cancellationToken);
        var contactName = call.RemoteExtension is null ? null : await db.Contacts.AsNoTracking()
            .Where(value => value.IsActive && value.Extension == call.RemoteExtension)
            .OrderByDescending(value => value.UpdatedAtUtc)
            .Select(value => value.Name).FirstOrDefaultAsync(cancellationToken);
        var relatedCalls = await db.Calls.AsNoTracking()
            .Where(value => value.DeviceId == call.DeviceId && value.CallId == call.CallId)
            .ToListAsync(cancellationToken);
        var rawEventCandidates = await db.RawEvents.AsNoTracking()
            .Where(value => value.DeviceId == call.DeviceId && value.CallId == call.CallId)
            .OrderBy(value => value.ReceivedAtUtc).ToListAsync(cancellationToken);
        var rawEvents = _occurrenceEventSelector.Select(
            call,
            relatedCalls,
            rawEventCandidates,
            TimeSpan.FromHours(_settings.Current.CorrelationWindowHours));
        var commandAudits = await db.CommandAudits.AsNoTracking()
            .Where(value => value.CallId == call.Id).OrderBy(value => value.RequestedAtUtc).ToListAsync(cancellationToken);
        var timeline = rawEvents.Select(value => new TimelineItem(
            ToLocal(value.ReceivedAtUtc), value.RawEventName, value.ProcessingStatus.ToString(), value.ParametersJson)).ToList();
        timeline.AddRange(call.HoldIntervals.SelectMany(interval => new[]
        {
            new TimelineItem(ToLocal(interval.StartedAtUtc), "HOLD", "Início da espera", null),
            new TimelineItem(ToLocal(interval.EndedAtUtc ?? interval.StartedAtUtc), "UNHOLD", "Fim da espera", null)
        }));
        timeline = timeline.OrderBy(value => value.LocalDateTime).ToList();
        var commandTimeline = commandAudits.Select(value => new TimelineItem(
            ToLocal(value.RequestedAtUtc), value.CommandType.ToString(),
            $"{value.Result ?? "Pendente"} (HTTP {value.HttpStatusCode?.ToString() ?? "-"})", value.ErrorMessageSanitized)).ToList();

        return new CallDetailsModel(
            MapCall(call, device.Name, contactName), device.MacAddress, device.IpAddress,
            call.LocalUriRaw, call.RemoteUriRaw,
            call.EstablishedAtUtc is null ? null : ToLocal(call.EstablishedAtUtc.Value),
            call.TerminatedAtUtc is null ? null : ToLocal(call.TerminatedAtUtc.Value),
            TimeSpan.FromSeconds(call.ConnectedDurationSeconds), TimeSpan.FromSeconds(call.HoldDurationSeconds),
            timeline, commandTimeline);
    }

    public async Task<IReadOnlyList<ActiveCallItem>> GetActiveCallsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var calls = await db.Calls.AsNoTracking().Where(call => ActiveStatuses.Contains(call.Status))
            .OrderBy(call => call.StartedAtUtc).ToListAsync(cancellationToken);
        var result = new List<ActiveCallItem>(calls.Count);
        foreach (var call in calls) result.Add(await MapActiveAsync(call, cancellationToken));
        return result;
    }

    public async Task<IReadOnlyList<DeviceItem>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Devices.AsNoTracking().OrderByDescending(value => value.IsEnabled).ThenBy(value => value.Name).ToListAsync(cancellationToken);
        var result = new List<DeviceItem>(rows.Count);
        foreach (var device in rows)
        {
            result.Add(new DeviceItem(
                device.Id, device.Name, device.MacAddress, device.IpAddress, device.LocalExtension,
                device.Model, device.Firmware, RegistrationLabel(device.RegistrationStatus),
                device.LastSeenUtc is null ? null : ToLocal(device.LastSeenUtc.Value),
                device.LastSeenUtc >= _timeProvider.GetUtcNow().AddMinutes(-5), device.IsEnabled,
                await _credentialStore.ExistsAsync(device.Id, cancellationToken), device.AllowedSourceIp ?? device.IpAddress,
                device.AnswerCommand, device.RejectCommand, device.EndCommand, device.SpeakerCommand, device.OkCommand,
                device.HoldCommand, device.ResumeCommand));
        }
        return result;
    }

    public async Task<DeviceItem> SaveDeviceAsync(DeviceEditModel model, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var device = model.Id is { } id ? await _devices.GetByIdAsync(id, cancellationToken) : null;
        var isNew = device is null;
        device ??= new Device { Id = Guid.NewGuid(), CreatedAtUtc = now };
        device.Name = model.Name;
        device.MacAddress = MacAddressNormalizer.Normalize(model.MacAddress);
        device.IpAddress = IpAddressNormalizer.Normalize(model.IpAddress);
        device.LocalExtension = model.LocalExtension;
        device.Model = model.Model;
        device.Firmware = model.Firmware;
        device.AllowedSourceIp = IpAddressNormalizer.Normalize(model.AllowedSourceIp);
        device.AnswerCommand = model.AnswerCommand;
        device.RejectCommand = model.RejectCommand;
        device.EndCommand = model.EndCommand;
        device.SpeakerCommand = model.SpeakerCommand;
        device.OkCommand = model.OkCommand;
        device.HoldCommand = model.HoldCommand;
        device.ResumeCommand = model.ResumeCommand;
        device.IsEnabled = model.IsEnabled;
        device.UpdatedAtUtc = now;
        if (isNew) await _devices.AddAsync(device, cancellationToken); else await _devices.UpdateAsync(device, cancellationToken);
        await _listenerConfiguration.RefreshAsync(false, cancellationToken);
        return (await GetDevicesAsync(cancellationToken)).Single(value => value.Id == device.Id);
    }

    public async Task DeactivateDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        var device = await _devices.GetByIdAsync(deviceId, cancellationToken)
            ?? throw new InvalidOperationException("Telefone não encontrado.");
        device.IsEnabled = false;
        device.UpdatedAtUtc = _timeProvider.GetUtcNow();
        await _devices.UpdateAsync(device, cancellationToken);
        await _listenerConfiguration.RefreshAsync(false, cancellationToken);
    }

    public Task SaveCredentialAsync(Guid deviceId, string userName, string password, CancellationToken cancellationToken = default)
        => _credentialStore.SaveAsync(deviceId, userName, password, cancellationToken);

    public Task RemoveCredentialAsync(Guid deviceId, CancellationToken cancellationToken = default)
        => _credentialStore.RemoveAsync(deviceId, cancellationToken);

    public async Task<IReadOnlyList<ContactItem>> SearchContactsAsync(string? search, CancellationToken cancellationToken = default)
        => (await _contacts.SearchAsync(search, cancellationToken)).Select(MapContact).ToList();

    public async Task<ContactItem> SaveContactAsync(ContactItem model, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var contact = model.Id == Guid.Empty ? null : await _contacts.GetByIdAsync(model.Id, cancellationToken);
        var isNew = contact is null;
        contact ??= new Contact { Id = Guid.NewGuid(), CreatedAtUtc = now };
        contact.Extension = model.Extension.Trim();
        contact.Name = model.Name;
        contact.Department = model.Department;
        contact.Notes = model.Notes;
        contact.IsActive = model.IsActive;
        contact.UpdatedAtUtc = now;
        if (isNew) await _contacts.AddAsync(contact, cancellationToken); else await _contacts.UpdateAsync(contact, cancellationToken);
        return MapContact(contact);
    }

    public async Task DeactivateContactAsync(Guid contactId, CancellationToken cancellationToken = default)
    {
        var contact = await _contacts.GetByIdAsync(contactId, cancellationToken)
            ?? throw new InvalidOperationException("Contato não encontrado.");
        contact.IsActive = false;
        contact.UpdatedAtUtc = _timeProvider.GetUtcNow();
        await _contacts.UpdateAsync(contact, cancellationToken);
    }

    public async Task<IReadOnlyList<RawEventItem>> GetRecentRawEventsAsync(bool unknownOnly, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var query = db.RawEvents.AsNoTracking().AsQueryable();
        if (unknownOnly) query = query.Where(value => value.EventType == TelephonyEventType.Unknown);
        var rows = await query.OrderByDescending(value => value.ReceivedAtUtc).Take(250)
            .ToListAsync(cancellationToken);
        return rows.Select(value => new RawEventItem(
            value.Id, ToLocal(value.ReceivedAtUtc), value.RawEventName, value.CallId,
            value.RemoteIp ?? "-", value.ProcessingStatus.ToString(), value.ProcessingError)).ToList();
    }

    public async Task<IReadOnlyList<CommandAuditItem>> GetRecentCommandAuditsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (from audit in db.CommandAudits.AsNoTracking()
                          join device in db.Devices.AsNoTracking() on audit.DeviceId equals device.Id
                          orderby audit.RequestedAtUtc descending
                          select new { Audit = audit, DeviceName = device.Name })
            .Take(250)
            .ToListAsync(cancellationToken);

        return rows.Select(value => new CommandAuditItem(
            value.Audit.Id,
            ToLocal(value.Audit.RequestedAtUtc),
            value.Audit.CompletedAtUtc is null ? null : ToLocal(value.Audit.CompletedAtUtc.Value),
            value.Audit.DeviceId,
            value.DeviceName,
            value.Audit.CallId,
            value.Audit.CommandType.ToPortugueseLabel(),
            value.Audit.HttpStatusCode,
            CommandResultLabel(value.Audit.Result),
            SensitiveDataSanitizer.Sanitize(value.Audit.ErrorMessageSanitized))).ToList();
    }

    public async Task<CommandResult> SendCommandAsync(Guid deviceId, Guid? callId, string commandType, string? overrideCommand = null, CancellationToken cancellationToken = default)
    {
        var gate = _deviceCommandGates.GetOrAdd(deviceId, static _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken))
        {
            return CommandBusyResult();
        }

        try
        {
            return await SendCommandCoreAsync(deviceId, callId, commandType, overrideCommand, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<CommandResult> SendCommandCoreAsync(Guid deviceId, Guid? callId, string commandType, string? overrideCommand, CancellationToken cancellationToken)
    {
        var device = await _devices.GetByIdAsync(deviceId, cancellationToken)
            ?? throw new InvalidOperationException("Telefone não encontrado.");
        var normalizedCommand = commandType.Trim().ToUpperInvariant();
        if (callId is { } selectedCallId &&
            normalizedCommand is "ANSWER" or "REJECT" or "END" or "HOLD" or "UNHOLD" or "RESUME")
        {
            var simulationCallId = await FindSimulationCallIdAsync(deviceId, selectedCallId, cancellationToken);
            if (simulationCallId is not null)
            {
                var simulatedEvent = normalizedCommand switch
                {
                    "ANSWER" => "ESTABLISHED",
                    "REJECT" => "REJECTED",
                    "END" => "TERMINATED",
                    "HOLD" => "HOLD",
                    _ => "UNHOLD"
                };
                await PublishSimulationEventAsync(device, simulationCallId, simulatedEvent, cancellationToken);
                if (simulatedEvent is "REJECTED" or "TERMINATED" &&
                    string.Equals(_simulationCallId, simulationCallId, StringComparison.Ordinal))
                {
                    _simulationCallId = null;
                }

                return new CommandResult(true, null, "Comando aplicado à chamada simulada.", TimeSpan.Zero);
            }
        }

        var (type, value) = normalizedCommand switch
        {
            "ANSWER" => (YealinkCommandType.Answer, device.AnswerCommand),
            "REJECT" => (YealinkCommandType.Reject, device.RejectCommand),
            "END" => (YealinkCommandType.End, device.EndCommand),
            "SPEAKER" => (YealinkCommandType.Speaker, device.SpeakerCommand),
            "OK" => (YealinkCommandType.Confirm, device.OkCommand),
            "HOLD" => (YealinkCommandType.Hold, device.HoldCommand),
            "UNHOLD" or "RESUME" => (YealinkCommandType.Resume, device.ResumeCommand),
            _ => (YealinkCommandType.Custom, commandType)
        };
        if (!string.IsNullOrWhiteSpace(overrideCommand)) value = overrideCommand;
        var result = await _commands.SendAsync(new YealinkCommandRequest(deviceId, callId, type, value), cancellationToken);
        return new CommandResult(result.CommandSent, result.HttpStatusCode, result.Message, result.Duration);
    }

    public async Task<CommandResult> TransferDirectAsync(
        Guid deviceId,
        Guid callId,
        string destination,
        CancellationToken cancellationToken = default)
    {
        var normalizedDestination = destination.Trim();
        if (normalizedDestination.Length is < 1 or > 32 || normalizedDestination.Any(character => !char.IsAsciiDigit(character)))
        {
            return new CommandResult(
                false,
                null,
                "Informe um destino com 1 a 32 números, sem letras ou símbolos.",
                TimeSpan.Zero);
        }

        await using (var db = await _dbFactory.CreateDbContextAsync(cancellationToken))
        {
            var call = await db.Calls.AsNoTracking().SingleOrDefaultAsync(
                value => value.Id == callId && value.DeviceId == deviceId,
                cancellationToken);
            if (call is null)
            {
                return new CommandResult(false, null, "A chamada não foi encontrada.", TimeSpan.Zero);
            }

            if (call.CallId.StartsWith(SimulationCallIds.Prefix, StringComparison.Ordinal))
            {
                return new CommandResult(
                    false,
                    null,
                    "A transferência direta só pode ser testada em uma chamada real.",
                    TimeSpan.Zero);
            }

            if (call.Status is not (CallStatus.Answered or CallStatus.InProgress or CallStatus.OnHold))
            {
                return new CommandResult(
                    false,
                    null,
                    "Atenda a chamada antes de iniciar a transferência direta.",
                    TimeSpan.Zero);
            }
        }

        var device = await _devices.GetByIdAsync(deviceId, cancellationToken);
        if (device is null || !device.IsEnabled)
        {
            return new CommandResult(false, null, "Telefone não encontrado ou desativado.", TimeSpan.Zero);
        }

        var gate = _deviceCommandGates.GetOrAdd(deviceId, static _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken))
        {
            return CommandBusyResult();
        }

        var totalDuration = TimeSpan.Zero;
        try
        {
            var sequence = new List<(string Key, string Step)>(normalizedDestination.Length + 2)
            {
                ("F1", "abrir a transferência")
            };
            sequence.AddRange(normalizedDestination.Select(
                digit => (digit.ToString(), $"digitar o destino {normalizedDestination}")));
            sequence.Add(("F1", "confirmar a transferência direta"));

            for (var index = 0; index < sequence.Count; index++)
            {
                var (key, step) = sequence[index];
                var command = await _commands.SendAsync(
                    new YealinkCommandRequest(deviceId, callId, YealinkCommandType.DirectTransfer, key),
                    cancellationToken);
                totalDuration += command.Duration;
                if (!command.CommandSent)
                {
                    return new CommandResult(
                        false,
                        command.HttpStatusCode,
                        $"Não foi possível {step}. {command.Message}",
                        totalDuration);
                }

                if (index < sequence.Count - 1)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(160), cancellationToken);
                }
            }

            return new CommandResult(
                true,
                200,
                $"Transferência direta enviada para {normalizedDestination}. Aguarde a confirmação do telefone.",
                totalDuration);
        }
        finally
        {
            gate.Release();
        }
    }

    private static CommandResult CommandBusyResult() => new(
        false,
        null,
        "Já existe um comando em andamento para este telefone. Aguarde e tente novamente.",
        TimeSpan.Zero);

    public async Task SimulateAsync(string eventName, CancellationToken cancellationToken = default)
    {
        var device = (await _devices.ListEnabledAsync(cancellationToken)).FirstOrDefault()
            ?? throw new InvalidOperationException("Cadastre um telefone antes de simular uma chamada.");
        var normalized = eventName.Trim().ToUpperInvariant();
        var activeSimulationCallId = _simulationCallId ??
            await FindActiveSimulationCallIdAsync(device.Id, cancellationToken);

        string simulationCallId;
        if (normalized == "INCOMING")
        {
            if (!string.IsNullOrWhiteSpace(activeSimulationCallId))
            {
                await PublishSimulationEventAsync(
                    device,
                    activeSimulationCallId,
                    "TERMINATED",
                    cancellationToken);
            }

            simulationCallId = CreateSimulationCallId();
        }
        else if (!string.IsNullOrWhiteSpace(activeSimulationCallId))
        {
            simulationCallId = activeSimulationCallId;
        }
        else if (normalized is "TERMINATED" or "MISSED" or "REJECTED")
        {
            throw new InvalidOperationException("Não há uma chamada simulada ativa para encerrar.");
        }
        else
        {
            simulationCallId = CreateSimulationCallId();
        }

        _simulationCallId = simulationCallId;
        await PublishSimulationEventAsync(device, simulationCallId, normalized, cancellationToken);
        if (normalized is "TERMINATED" or "MISSED" or "REJECTED") _simulationCallId = null;
    }

    private async Task PublishSimulationEventAsync(
        Device device,
        string simulationCallId,
        string eventName,
        CancellationToken cancellationToken)
    {
        var normalized = eventName.Trim().ToUpperInvariant();
        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["evento"] = [normalized],
            ["mac"] = [device.MacAddress],
            ["ip_tel"] = [device.IpAddress],
            ["modelo"] = [device.Model ?? "Yealink"],
            ["firmware"] = [device.Firmware ?? ""],
            ["ramal_local"] = [device.LocalExtension],
            ["local"] = [$"sip:{device.LocalExtension}@simulacao.local"],
            ["remote"] = ["sip:2197@simulacao.local"],
            ["nome_remoto"] = ["Arthur (simulação)"],
            ["call_id"] = [simulationCallId]
        };
        var query = "?" + string.Join('&', values.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value[0])}"));
        var incoming = new IncomingTelephonyEvent
        {
            Id = Guid.NewGuid(),
            ReceivedAtUtc = _timeProvider.GetUtcNow(),
            RemoteIp = device.AllowedSourceIp ?? device.IpAddress,
            RawEventName = normalized,
            EventName = TelephonyEventNames.Normalize(normalized),
            IsKnownEvent = TelephonyEventNames.IsKnown(normalized),
            MacAddress = device.MacAddress,
            PhoneIp = device.IpAddress,
            Model = device.Model,
            Firmware = device.Firmware,
            LocalExtension = device.LocalExtension,
            LocalUri = values["local"][0],
            RemoteUri = values["remote"][0],
            RemoteDisplayName = values["nome_remoto"][0],
            CallId = simulationCallId,
            CallerId = values["nome_remoto"][0],
            QueryString = query,
            Parameters = values,
            AdditionalParameters = new Dictionary<string, IReadOnlyList<string>>()
        };
        await _eventStore.SaveReceivedAsync(incoming, cancellationToken);
        await _eventQueue.EnqueueAsync(incoming, cancellationToken);
    }

    private async Task<string?> FindSimulationCallIdAsync(
        Guid deviceId,
        Guid callId,
        CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Calls.AsNoTracking()
            .Where(call => call.Id == callId &&
                           call.DeviceId == deviceId &&
                           call.CallId.StartsWith(SimulationCallIds.Prefix))
            .Select(call => call.CallId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<string?> FindActiveSimulationCallIdAsync(
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Calls.AsNoTracking()
            .Where(call => call.DeviceId == deviceId &&
                           call.CallId.StartsWith(SimulationCallIds.Prefix) &&
                           ActiveStatuses.Contains(call.Status))
            .OrderByDescending(call => call.LastEventAtUtc ?? call.CreatedAtUtc)
            .Select(call => call.CallId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private string CreateSimulationCallId()
        => $"{SimulationCallIds.Prefix}{_timeProvider.GetUtcNow():yyyyMMddHHmmssfff}-{Guid.NewGuid():N}";

    public async Task<IReadOnlyDictionary<string, string>> GenerateYealinkUrlsAsync(Guid deviceId, bool includeToken, CancellationToken cancellationToken = default)
    {
        _ = await _devices.GetByIdAsync(deviceId, cancellationToken) ?? throw new InvalidOperationException("Telefone não encontrado.");
        var token = includeToken ? await _secrets.GetAsync(ListenerTokenKey, cancellationToken) : null;
        if (includeToken && string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Configure um token do receptor antes de gerar URLs com token.");
        }
        var generator = new YealinkActionUrlGenerator(_settings.Current.GetPublicBaseUri().ToString(), token);
        return generator.GenerateAll(includeToken).ToDictionary(pair => TelephonyEventParser.ToActionUrlName(pair.Key), pair => pair.Value);
    }

    public async Task<PostCallFormOptions> GetPostCallFormOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var localRegistrations = await db.CallServiceRecords.AsNoTracking()
            .Select(value => value.Registration)
            .Distinct()
            .OrderBy(value => value)
            .ToListAsync(cancellationToken);
        var savedSectors = await db.CallServiceRecords.AsNoTracking()
            .Select(value => value.Sector)
            .Distinct()
            .ToListAsync(cancellationToken);
        var contactSectors = await db.Contacts.AsNoTracking()
            .Where(value => value.IsActive && value.Department != null && value.Department != string.Empty)
            .Select(value => value.Department!)
            .Distinct()
            .ToListAsync(cancellationToken);
        var localLocalityRecords = await db.CallServiceRecords.AsNoTracking()
            .Where(value => value.Locality != string.Empty)
            .Select(value => new { value.Locality, value.Sector })
            .Distinct()
            .ToListAsync(cancellationToken);
        var localLocalities = localLocalityRecords
            .Select(value => MapLocality(value.Locality, value.Sector))
            .Where(value => value is not null)
            .Cast<PostCallLocalityOption>()
            .DistinctBy(value => value.Code)
            .ToList();
        var localSectors = savedSectors.Concat(contactSectors)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (!_settings.Current.OracleCatalogEnabled)
        {
            return new PostCallFormOptions(localRegistrations, localSectors, localLocalities);
        }

        try
        {
            var password = await _secrets.GetAsync(
                OracleCatalogCredentials.PasswordSecretKey,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(password))
            {
                return new PostCallFormOptions(
                    localRegistrations,
                    localSectors,
                    localLocalities,
                    "Catálogos Oracle ativados, mas a credencial ainda não foi configurada. Usando dados locais.");
            }

            var oracle = await _oracleCatalogReader.ReadAsync(
                _settings.Current.OracleDataSource,
                _settings.Current.OracleUserId,
                password,
                cancellationToken);
            return new PostCallFormOptions(
                MergeCatalog(oracle.Registrations, localRegistrations),
                MergeCatalog(oracle.Sectors, localSectors),
                oracle.Localities
                    .Select(value => new PostCallLocalityOption(
                        value.Code,
                        value.Description,
                        value.SectorCode))
                    .ToList());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Falha ao carregar os catálogos Oracle somente leitura: {Error}",
                SensitiveDataSanitizer.SanitizeException(exception));
            return new PostCallFormOptions(
                localRegistrations,
                localSectors,
                localLocalities,
                "O Oracle não respondeu. O formulário continua com os dados locais já conhecidos.");
        }
    }

    private static PostCallLocalityOption? MapLocality(string locality, string sector)
    {
        if (!TryParseCatalogCode(locality, out var localityCode) ||
            !TryParseCatalogCode(sector, out var sectorCode))
        {
            return null;
        }

        var separator = locality.IndexOf(" - ", StringComparison.Ordinal);
        var description = separator >= 0 ? locality[(separator + 3)..].Trim() : locality.Trim();
        return string.IsNullOrWhiteSpace(description)
            ? null
            : new PostCallLocalityOption(localityCode, description, sectorCode);
    }

    private static bool TryParseCatalogCode(string value, out int code)
    {
        var separator = value.IndexOf(" - ", StringComparison.Ordinal);
        var candidate = separator >= 0 ? value[..separator] : value;
        return int.TryParse(candidate.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out code) && code > 0;
    }

    private static IReadOnlyList<string> MergeCatalog(
        IReadOnlyList<string> oracleValues,
        IReadOnlyList<string> localValues)
        => oracleValues
            .Concat(localValues)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    public async Task SavePostCallRecordAsync(
        PostCallRecordInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var registration = RequireValue(input.Registration, "Matrícula", 80);
        var sector = RequireValue(input.Sector, "Setor", 200);
        var attendanceType = RequireValue(input.AttendanceType, "Tipo de atendimento", 80);
        var report = RequireValue(input.Report, "Relato", 4000);
        var locality = RequireValue(input.Locality, "Localidade", 160);
        var performedService = RequireValue(input.PerformedService, "Serviço realizado", 2000);
        if (!TryParseCatalogCode(locality, out _))
        {
            throw new InvalidOperationException("Selecione uma localidade válida.");
        }
        if (!AttendanceTypeOptions.All.Contains(attendanceType, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("Selecione um tipo de atendimento válido.");
        }

        var remoteAssistance = attendanceType is AttendanceTypeOptions.Vnc or AttendanceTypeOptions.AnyDesk;
        var ipOrCode = string.IsNullOrWhiteSpace(input.IpOrCode) ? null : input.IpOrCode.Trim();
        if (remoteAssistance && string.IsNullOrWhiteSpace(ipOrCode))
        {
            throw new InvalidOperationException("Informe o IP/CÓDIGO usado no atendimento remoto.");
        }
        if (ipOrCode is not null && (ipOrCode.Length > 120 || ipOrCode.Any(value => !char.IsDigit(value) && value != '.')))
        {
            throw new InvalidOperationException("IP/CÓDIGO aceita somente números e pontos.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var call = await db.Calls.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == input.CallId,
            cancellationToken) ?? throw new InvalidOperationException("A ligação não foi encontrada.");
        if (call.CallId.StartsWith(SimulationCallIds.Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Ligações de simulação não aceitam registro de atendimento.");
        }

        var now = _timeProvider.GetUtcNow();
        var record = await db.CallServiceRecords.SingleOrDefaultAsync(
            value => value.CallId == input.CallId,
            cancellationToken);
        if (record is null)
        {
            record = new CallServiceRecord
            {
                Id = Guid.NewGuid(),
                CallId = input.CallId,
                CreatedAtUtc = now
            };
            await db.CallServiceRecords.AddAsync(record, cancellationToken);
        }

        record.Registration = registration;
        record.Sector = sector;
        record.AttendanceType = attendanceType;
        record.IpOrCode = remoteAssistance ? ipOrCode : null;
        record.Report = report;
        record.Locality = locality;
        record.Service = OracleTelephoneServiceOrderRules.OrderTypeLabel;
        record.PerformedService = performedService;
        var synchronizeWithOracle = _settings.Current.OracleServiceOrderWriteEnabled;
        record.OracleSyncStatus = synchronizeWithOracle
            ? OracleServiceOrderSyncStatuses.Pending
            : OracleServiceOrderSyncStatuses.NotRequested;
        record.OracleIntegrationKey ??= $"SCMJF:{input.CallId:N}";
        record.OracleOperatorUser = Environment.UserName.Trim().ToUpperInvariant();
        record.OracleSyncError = null;
        record.UpdatedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);

        if (synchronizeWithOracle)
        {
            var result = await _oracleServiceOrderSynchronizer.SynchronizeAsync(record.Id, cancellationToken);
            if (result.Status == OracleServiceOrderSyncStatuses.Rejected)
            {
                throw new InvalidOperationException(
                    result.Message ?? "O Oracle rejeitou os dados do atendimento.");
            }
        }
    }

    private void OnNotificationPublished(object? sender, CallNotification notification)
    {
        if (Volatile.Read(ref _disposed) == 0 && !_notificationChannel.Writer.TryWrite(notification))
        {
            _logger.LogWarning("A atualização visual da chamada não pôde ser enfileirada.");
        }
    }

    private async Task ProcessNotificationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var notification in _notificationChannel.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    if (notification.Kind == CallNotificationKind.Ended)
                    {
                        CallEnded?.Invoke(this, notification.Call.Id);
                        if (ShouldRequestPostCall(notification.Call) &&
                            !await HasPostCallRecordAsync(notification.Call.Id, cancellationToken))
                        {
                            var context = await MapPostCallContextAsync(notification.Call, cancellationToken);
                            PostCallRequired?.Invoke(this, context);
                        }
                        continue;
                    }

                    var item = await MapActiveAsync(notification.Call, cancellationToken);
                    if (notification.Kind == CallNotificationKind.Incoming) IncomingCall?.Invoke(this, item);
                    else ActiveCallChanged?.Invoke(this, item);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        "Não foi possível publicar atualização visual da chamada: {ExceptionType}",
                        exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task<bool> HasPostCallRecordAsync(Guid callId, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.CallServiceRecords.AsNoTracking()
            .AnyAsync(value => value.CallId == callId, cancellationToken);
    }

    private async Task<PostCallContext> MapPostCallContextAsync(Call call, CancellationToken cancellationToken)
    {
        var device = await _devices.GetByIdAsync(call.DeviceId, cancellationToken);
        var contact = call.RemoteExtension is null
            ? null
            : await _contacts.GetActiveByExtensionAsync(call.RemoteExtension, cancellationToken);
        return new PostCallContext(
            call.Id,
            contact?.Name ?? call.DisplayedRemoteName ?? call.CallerIdRaw ?? "Número desconhecido",
            call.RemoteExtension ?? "-",
            call.LocalExtension ?? device?.LocalExtension ?? "-",
            device?.Name ?? "Telefone",
            call.Direction.ToPortugueseLabel(),
            ToLocal(call.StartedAtUtc ?? call.CreatedAtUtc),
            ToLocal(call.TerminatedAtUtc ?? call.UpdatedAtUtc));
    }

    private static bool ShouldRequestPostCall(Call call) =>
        !call.CallId.StartsWith(SimulationCallIds.Prefix, StringComparison.Ordinal) &&
        (call.EstablishedAtUtc is not null || call.ConnectedDurationSeconds > 0 || call.TalkDurationSeconds > 0);

    private static string RequireValue(string? value, string fieldName, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new InvalidOperationException($"Preencha o campo {fieldName}.");
        }
        if (normalized.Length > maximumLength)
        {
            throw new InvalidOperationException($"O campo {fieldName} excede o limite de {maximumLength} caracteres.");
        }
        return normalized;
    }

    private async Task<ActiveCallItem> MapActiveAsync(Call call, CancellationToken cancellationToken)
    {
        var device = await _devices.GetByIdAsync(call.DeviceId, cancellationToken);
        var contact = call.RemoteExtension is null ? null : await _contacts.GetActiveByExtensionAsync(call.RemoteExtension, cancellationToken);
        return new ActiveCallItem(
            call.Id, call.DeviceId, device?.Name ?? "Telefone", call.Direction.ToPortugueseLabel(),
            contact?.Name ?? call.DisplayedRemoteName ?? call.CallerIdRaw ?? "Número desconhecido", call.RemoteExtension ?? "-",
            call.LocalExtension ?? device?.LocalExtension ?? "-", call.Status.ToPortugueseLabel(),
            ToLocal(call.StartedAtUtc ?? call.CreatedAtUtc), call.Status == CallStatus.Ringing,
            call.Status == CallStatus.Ringing, call.Status.CanEnd(), call.Status.CanHold(), call.Status.CanResume(),
            call.Direction);
    }

    private static async Task<IReadOnlyList<CallListItem>> QueryCallItems(
        TelefoniaDbContext db, IQueryable<Call> calls, CancellationToken cancellationToken)
    {
        var rows = await (from call in calls
                          join device in db.Devices.AsNoTracking() on call.DeviceId equals device.Id
                          let contactName = db.Contacts.AsNoTracking()
                              .Where(contact => contact.IsActive && contact.Extension == call.RemoteExtension)
                              .OrderByDescending(contact => contact.UpdatedAtUtc)
                              .Select(contact => contact.Name)
                              .FirstOrDefault()
                          select new { Call = call, DeviceName = device.Name, ContactName = contactName })
            .ToListAsync(cancellationToken);
        return rows.Select(row => MapCall(row.Call, row.DeviceName, row.ContactName)).ToList();
    }

    private static CallListItem MapCall(Call call, string deviceName, string? contactName) => new(
        call.Id, call.DeviceId, deviceName, ToLocal(call.StartedAtUtc ?? call.CreatedAtUtc),
        call.Direction.ToPortugueseLabel(), contactName ?? call.DisplayedRemoteName ?? call.CallerIdRaw ?? "Número desconhecido",
        call.RemoteExtension ?? "-", call.LocalExtension ?? "-", call.Status.ToPortugueseLabel(),
        TimeSpan.FromSeconds(call.RingDurationSeconds), TimeSpan.FromSeconds(call.TalkDurationSeconds),
        TimeSpan.FromSeconds(call.TotalDurationSeconds), call.WasTransferred);

    private static ContactItem MapContact(Contact value)
        => new(value.Id, value.Extension, value.Name, value.Department, value.Notes, value.IsActive);

    private static bool TryParseDirection(string? label, out CallDirection direction)
    {
        direction = label switch { "Recebida" => CallDirection.Incoming, "Efetuada" => CallDirection.Outgoing, "Desconhecida" => CallDirection.Unknown, _ => CallDirection.Unknown };
        return label is "Recebida" or "Efetuada" or "Desconhecida";
    }

    private static bool TryParseStatus(string? label, out CallStatus status)
    {
        foreach (var candidate in Enum.GetValues<CallStatus>())
        {
            if (candidate.ToPortugueseLabel().Equals(label, StringComparison.OrdinalIgnoreCase)) { status = candidate; return true; }
        }
        status = CallStatus.Incomplete;
        return false;
    }

    private static string RegistrationLabel(DeviceRegistrationStatus value) => value switch
    {
        DeviceRegistrationStatus.Registered => "Registrado",
        DeviceRegistrationStatus.Unregistered => "Não registrado",
        DeviceRegistrationStatus.RegistrationFailed => "Falha no registro",
        _ => "Desconhecido"
    };

    private static string CommandResultLabel(string? value) => value switch
    {
        "Sent" => "Enviado",
        "Failed" => "Falhou",
        null or "" => "Pendente",
        _ => SensitiveDataSanitizer.Sanitize(value) ?? "Pendente"
    };

    private static DateTimeOffset LocalToUtc(DateTime local)
        => new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), DisplayTimeZone));

    private static DateTime ToLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, DisplayTimeZone).DateTime;

    private static TimeZoneInfo ResolveTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time"); }
    }

    private static readonly CallStatus[] ActiveStatuses =
        [CallStatus.Ringing, CallStatus.Dialing, CallStatus.Answered, CallStatus.InProgress, CallStatus.OnHold];

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _notifications.NotificationPublished -= OnNotificationPublished;
        _notificationChannel.Writer.TryComplete();
        _notificationCancellation.Cancel();
        try
        {
            _notificationPump.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException exception) when (
            exception.InnerExceptions.All(inner => inner is OperationCanceledException))
        {
        }
        finally
        {
            _notificationCancellation.Dispose();
        }

        foreach (var gate in _deviceCommandGates.Values)
        {
            gate.Dispose();
        }
    }
}
