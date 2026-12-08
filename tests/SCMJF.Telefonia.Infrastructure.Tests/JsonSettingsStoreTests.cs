using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class JsonSettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoadRoundTripsNonSecretSettingsAtomically()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var settings = new TelefoniaSettings
        {
            ListenAddress = "127.0.0.1",
            Port = 18088,
            ReceiverAddress = "172.18.2.6",
            RequireToken = true,
            ReceiverTokenConfigured = true,
            PopupSoundPath = Path.Combine(temporary.Paths.RootDirectory, "toque.mp3"),
            CorrelationWindowHours = 24,
            BackupRetentionDays = 14,
            Theme = "Escuro",
            DurationFormat = "compacto",
            OracleCatalogEnabled = true,
            OracleDataSource = "bd01:1521/prd",
            OracleUserId = "DBAMV",
            OraclePasswordConfigured = true,
            OracleServiceOrderWriteEnabled = true,
            OracleDefaultOfficeId = 29
        };

        using (var writer = new JsonSettingsStore(temporary.Paths))
        {
            await writer.SaveAsync(settings);
        }

        TelefoniaSettings loaded;
        using (var reader = new JsonSettingsStore(temporary.Paths))
        {
            loaded = await reader.LoadAsync();
        }

        Assert.Equal("127.0.0.1", loaded.ListenAddress);
        Assert.Equal(18088, loaded.Port);
        Assert.Equal(24, loaded.CorrelationWindowHours);
        Assert.Equal(14, loaded.BackupRetentionDays);
        Assert.True(loaded.RequireToken);
        Assert.True(loaded.ReceiverTokenConfigured);
        Assert.Equal(settings.PopupSoundPath, loaded.PopupSoundPath);
        Assert.Equal("Escuro", loaded.Theme);
        Assert.Equal("compacto", loaded.DurationFormat);
        Assert.True(loaded.OracleCatalogEnabled);
        Assert.Equal("bd01:1521/prd", loaded.OracleDataSource);
        Assert.Equal("DBAMV", loaded.OracleUserId);
        Assert.True(loaded.OraclePasswordConfigured);
        Assert.True(loaded.OracleServiceOrderWriteEnabled);
        Assert.Equal(29, loaded.OracleDefaultOfficeId);
        Assert.False(File.Exists(temporary.Paths.SettingsPath + ".tmp"));

        var json = await File.ReadAllTextAsync(temporary.Paths.SettingsPath);
        Assert.DoesNotContain("\"password\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"senha\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"secret\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"token\":", json, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("toque.mp3")]
    [InlineData("toque.WAV")]
    [InlineData("toque.wma")]
    [InlineData("toque.m4a")]
    [InlineData("toque.aac")]
    public void SupportedPopupSoundFormatsAreAccepted(string fileName)
    {
        var settings = new TelefoniaSettings
        {
            PopupSoundPath = Path.GetFullPath(fileName)
        };

        settings.Validate();
        Assert.True(TelefoniaSettings.IsSupportedPopupSound(settings.PopupSoundPath));
    }

    [Theory]
    [InlineData("toque.ogg")]
    [InlineData("toque.txt")]
    [InlineData("toque")]
    public void UnsupportedPopupSoundFormatsAreRejected(string fileName)
    {
        var settings = new TelefoniaSettings
        {
            PopupSoundPath = Path.GetFullPath(fileName)
        };

        Assert.Throws<InvalidOperationException>(settings.Validate);
    }

    [Fact]
    public async Task SaveInvalidSettingsDoesNotOverwriteLastValidFile()
    {
        using var temporary = new TemporaryApplicationDirectory();
        using var store = new JsonSettingsStore(temporary.Paths);
        await store.SaveAsync(new TelefoniaSettings { Port = 8088 });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SaveAsync(new TelefoniaSettings { Port = 0 }));

        using var reopened = new JsonSettingsStore(temporary.Paths);
        var loaded = await reopened.LoadAsync();
        Assert.Equal(8088, loaded.Port);
    }
}
