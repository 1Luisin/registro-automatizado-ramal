using System.Text;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class DpapiSecretStoreTests
{
    [Fact]
    public async Task SecretStoreProtectsOverwritesAndRemovesSecretForCurrentWindowsUser()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temporary = new TemporaryApplicationDirectory();
        ISecretStore store = new DpapiSecretStore(temporary.Paths);
        const string key = "device/805E0C22913E/password";
        const string originalSecret = "Senha-Yealink-ç-2026!";
        const string replacementSecret = "Nova-senha-2026!";

        await store.SaveAsync(key, originalSecret);

        Assert.True(await store.ExistsAsync(key));
        Assert.Equal(originalSecret, await store.GetAsync(key));
        var secretFile = Assert.Single(Directory.GetFiles(temporary.Paths.SecretDirectory, "*.bin"));
        var protectedBytes = await File.ReadAllBytesAsync(secretFile);
        var plaintextBytes = Encoding.UTF8.GetBytes(originalSecret);
        Assert.Equal(-1, protectedBytes.AsSpan().IndexOf(plaintextBytes));

        await store.SaveAsync(key, replacementSecret);

        Assert.Equal(replacementSecret, await store.GetAsync(key));
        Assert.Single(Directory.GetFiles(temporary.Paths.SecretDirectory, "*.bin"));

        await store.RemoveAsync(key);

        Assert.False(await store.ExistsAsync(key));
        Assert.Null(await store.GetAsync(key));
        Assert.Empty(Directory.GetFiles(temporary.Paths.SecretDirectory, "*.bin"));
    }
}
