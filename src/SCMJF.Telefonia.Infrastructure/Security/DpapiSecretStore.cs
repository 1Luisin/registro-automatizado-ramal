using System.Security.Cryptography;
using System.Text;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.Infrastructure.Security;

public sealed class DpapiSecretStore(ApplicationPaths paths) : ISecretStore, IDisposable
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SCMJF.Telefonia/DPAPI/v1");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task SaveAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        ArgumentNullException.ThrowIfNull(secret);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            paths.EnsureCreated();
            var plaintext = Encoding.UTF8.GetBytes(secret);
            try
            {
                var protectedBytes = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
                var filePath = GetFilePath(key);
                var temporary = filePath + ".tmp";
                await File.WriteAllBytesAsync(temporary, protectedBytes, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, filePath, true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var filePath = GetFilePath(key);
            if (!File.Exists(filePath))
            {
                return null;
            }

            var protectedBytes = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
            var plaintext = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException(
                "A credencial protegida não pôde ser aberta pelo usuário atual do Windows. Atualize a credencial do telefone.",
                exception);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(File.Exists(GetFilePath(key)));
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var filePath = GetFilePath(key);
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private string GetFilePath(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Path.Combine(paths.SecretDirectory, Convert.ToHexString(hash) + ".bin");
    }

    private static void ValidateKey(string key)
        => ArgumentException.ThrowIfNullOrWhiteSpace(key);

    public void Dispose() => _gate.Dispose();
}
