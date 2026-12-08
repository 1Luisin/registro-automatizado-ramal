namespace SCMJF.Telefonia.App.Services;

public interface ITelefoniaFacade
{
    event EventHandler<ActiveCallItem>? IncomingCall;
    event EventHandler<ActiveCallItem>? ActiveCallChanged;
    event EventHandler<Guid>? CallEnded;
    event EventHandler<PostCallContext>? PostCallRequired;

    Task<DashboardSnapshot> GetDashboardAsync(CancellationToken cancellationToken = default);
    Task<CallSearchResult> SearchCallsAsync(CallSearchFilter filter, CancellationToken cancellationToken = default);
    Task<CallDetailsModel?> GetCallDetailsAsync(Guid callId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ActiveCallItem>> GetActiveCallsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DeviceItem>> GetDevicesAsync(CancellationToken cancellationToken = default);
    Task<DeviceItem> SaveDeviceAsync(DeviceEditModel device, CancellationToken cancellationToken = default);
    Task DeactivateDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task SaveCredentialAsync(Guid deviceId, string userName, string password, CancellationToken cancellationToken = default);
    Task RemoveCredentialAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContactItem>> SearchContactsAsync(string? search, CancellationToken cancellationToken = default);
    Task<ContactItem> SaveContactAsync(ContactItem contact, CancellationToken cancellationToken = default);
    Task DeactivateContactAsync(Guid contactId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RawEventItem>> GetRecentRawEventsAsync(bool unknownOnly, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CommandAuditItem>> GetRecentCommandAuditsAsync(CancellationToken cancellationToken = default);
    Task<CommandResult> SendCommandAsync(Guid deviceId, Guid? callId, string commandType, string? overrideCommand = null, CancellationToken cancellationToken = default);
    Task<CommandResult> TransferDirectAsync(Guid deviceId, Guid callId, string destination, CancellationToken cancellationToken = default);
    Task SimulateAsync(string eventName, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, string>> GenerateYealinkUrlsAsync(Guid deviceId, bool includeToken, CancellationToken cancellationToken = default);
    Task<PostCallFormOptions> GetPostCallFormOptionsAsync(CancellationToken cancellationToken = default);
    Task SavePostCallRecordAsync(PostCallRecordInput input, CancellationToken cancellationToken = default);
}
