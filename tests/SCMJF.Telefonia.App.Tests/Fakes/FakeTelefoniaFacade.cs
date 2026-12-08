using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Tests.Fakes;

internal sealed class FakeTelefoniaFacade : ITelefoniaFacade
{
    public event EventHandler<ActiveCallItem>? IncomingCall;
    public event EventHandler<ActiveCallItem>? ActiveCallChanged;
    public event EventHandler<Guid>? CallEnded;
    public event EventHandler<PostCallContext>? PostCallRequired;

    public IReadOnlyList<ActiveCallItem> ActiveCalls { get; set; } = [];
    public IReadOnlyList<DeviceItem> Devices { get; set; } = [];
    public IReadOnlyList<ContactItem> Contacts { get; set; } = [];
    public IReadOnlyList<RawEventItem> RawEvents { get; set; } = [];
    public IReadOnlyList<CommandAuditItem> CommandAudits { get; set; } = [];
    public CallSearchResult SearchResult { get; set; } = new([], 0);
    public CallSearchFilter? LastSearchFilter { get; private set; }
    public Func<Guid, Guid?, string, string?, CancellationToken, Task<CommandResult>>? CommandHandler { get; set; }
    public Func<Guid, Guid, string, CancellationToken, Task<CommandResult>>? DirectTransferHandler { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<ActiveCallItem>>>? ActiveCallsHandler { get; set; }
    public Func<DeviceEditModel, CancellationToken, Task<DeviceItem>>? SaveDeviceHandler { get; set; }
    public Func<ContactItem, CancellationToken, Task<ContactItem>>? SaveContactHandler { get; set; }
    public Func<string, CancellationToken, Task>? SimulationHandler { get; set; }
    public Func<PostCallRecordInput, CancellationToken, Task>? SavePostCallRecordHandler { get; set; }
    public PostCallFormOptions PostCallOptions { get; set; } = new([], [], []);
    public int CommandCallCount { get; private set; }
    public int DirectTransferCallCount { get; private set; }
    public int CredentialSaveCallCount { get; private set; }
    public int GetDevicesCallCount { get; private set; }
    public int SearchContactsCallCount { get; private set; }

    public Task<DashboardSnapshot> GetDashboardAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new DashboardSnapshot(
            false,
            "127.0.0.1:8088",
            0,
            ActiveCalls.Count,
            0,
            0,
            0,
            TimeSpan.Zero,
            []));

    public Task<CallSearchResult> SearchCallsAsync(
        CallSearchFilter filter,
        CancellationToken cancellationToken = default)
    {
        LastSearchFilter = filter;
        return Task.FromResult(SearchResult);
    }

    public Task<CallDetailsModel?> GetCallDetailsAsync(
        Guid callId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<CallDetailsModel?>(null);

    public Task<IReadOnlyList<ActiveCallItem>> GetActiveCallsAsync(
        CancellationToken cancellationToken = default)
        => ActiveCallsHandler?.Invoke(cancellationToken) ?? Task.FromResult(ActiveCalls);

    public Task<IReadOnlyList<DeviceItem>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        GetDevicesCallCount++;
        return Task.FromResult(Devices);
    }

    public Task<DeviceItem> SaveDeviceAsync(
        DeviceEditModel device,
        CancellationToken cancellationToken = default)
        => SaveDeviceHandler?.Invoke(device, cancellationToken) ?? throw new NotSupportedException();

    public Task DeactivateDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task SaveCredentialAsync(
        Guid deviceId,
        string userName,
        string password,
        CancellationToken cancellationToken = default)
    {
        CredentialSaveCallCount++;
        return Task.CompletedTask;
    }

    public Task RemoveCredentialAsync(Guid deviceId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<ContactItem>> SearchContactsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        SearchContactsCallCount++;
        return Task.FromResult(Contacts);
    }

    public Task<ContactItem> SaveContactAsync(
        ContactItem contact,
        CancellationToken cancellationToken = default)
        => SaveContactHandler?.Invoke(contact, cancellationToken) ?? Task.FromResult(contact);

    public Task DeactivateContactAsync(Guid contactId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<RawEventItem>> GetRecentRawEventsAsync(
        bool unknownOnly,
        CancellationToken cancellationToken = default)
        => Task.FromResult(RawEvents);

    public Task<IReadOnlyList<CommandAuditItem>> GetRecentCommandAuditsAsync(
        CancellationToken cancellationToken = default)
        => Task.FromResult(CommandAudits);

    public Task<CommandResult> SendCommandAsync(
        Guid deviceId,
        Guid? callId,
        string commandType,
        string? overrideCommand = null,
        CancellationToken cancellationToken = default)
    {
        CommandCallCount++;
        return CommandHandler?.Invoke(deviceId, callId, commandType, overrideCommand, cancellationToken)
            ?? Task.FromResult(new CommandResult(true, 200, "Comando enviado.", TimeSpan.Zero));
    }

    public Task<CommandResult> TransferDirectAsync(
        Guid deviceId,
        Guid callId,
        string destination,
        CancellationToken cancellationToken = default)
    {
        DirectTransferCallCount++;
        return DirectTransferHandler?.Invoke(deviceId, callId, destination, cancellationToken)
            ?? Task.FromResult(new CommandResult(true, 200, "Transferência direta enviada.", TimeSpan.Zero));
    }

    public Task SimulateAsync(string eventName, CancellationToken cancellationToken = default)
        => SimulationHandler?.Invoke(eventName, cancellationToken) ?? Task.CompletedTask;

    public Task<IReadOnlyDictionary<string, string>> GenerateYealinkUrlsAsync(
        Guid deviceId,
        bool includeToken,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(
            new Dictionary<string, string>(StringComparer.Ordinal));

    public Task<PostCallFormOptions> GetPostCallFormOptionsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(PostCallOptions);

    public Task SavePostCallRecordAsync(PostCallRecordInput input, CancellationToken cancellationToken = default)
        => SavePostCallRecordHandler?.Invoke(input, cancellationToken) ?? Task.CompletedTask;

    public void RaiseIncomingCall(ActiveCallItem call) => IncomingCall?.Invoke(this, call);

    public void RaiseActiveCallChanged(ActiveCallItem call) => ActiveCallChanged?.Invoke(this, call);

    public void RaiseCallEnded(Guid callId) => CallEnded?.Invoke(this, callId);

    public void RaisePostCallRequired(PostCallContext context) => PostCallRequired?.Invoke(this, context);
}
