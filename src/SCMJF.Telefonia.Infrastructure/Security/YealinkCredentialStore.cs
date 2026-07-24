using System.Text.Json;
using SCMJF.Telefonia.Core.Abstractions;

namespace SCMJF.Telefonia.Infrastructure.Security;

public sealed record YealinkCredential(string UserName, string Password);

public interface IYealinkCredentialStore
{
    Task SaveAsync(Guid deviceId, string userName, string password, CancellationToken cancellationToken = default);
    Task<YealinkCredential?> GetAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Guid deviceId, CancellationToken cancellationToken = default);
    Task RemoveAsync(Guid deviceId, CancellationToken cancellationToken = default);
}

public sealed class YealinkCredentialStore(ISecretStore secretStore) : IYealinkCredentialStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task SaveAsync(Guid deviceId, string userName, string password, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentNullException.ThrowIfNull(password);
        var serialized = JsonSerializer.Serialize(new YealinkCredential(userName, password), JsonOptions);
        return secretStore.SaveAsync(GetKey(deviceId), serialized, cancellationToken);
    }

    public async Task<YealinkCredential?> GetAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        var serialized = await secretStore.GetAsync(GetKey(deviceId), cancellationToken).ConfigureAwait(false);
        return serialized is null ? null : JsonSerializer.Deserialize<YealinkCredential>(serialized, JsonOptions);
    }

    public Task<bool> ExistsAsync(Guid deviceId, CancellationToken cancellationToken = default)
        => secretStore.ExistsAsync(GetKey(deviceId), cancellationToken);

    public Task RemoveAsync(Guid deviceId, CancellationToken cancellationToken = default)
        => secretStore.RemoveAsync(GetKey(deviceId), cancellationToken);

    private static string GetKey(Guid deviceId) => $"yealink/{deviceId:N}/credential";
}
