using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Maintenance;

public sealed class DiagnosticPackageService(
    ApplicationPaths paths,
    ISettingsStore settings,
    IDatabaseMaintenanceService maintenance) : IDiagnosticPackageService
{
    private static readonly JsonSerializerOptions DiagnosticJsonOptions = new() { WriteIndented = true };

    public async Task<string> CreateAsync(CancellationToken cancellationToken = default)
    {
        paths.EnsureCreated();
        var target = Path.Combine(paths.DiagnosticDirectory, $"SCMJF-Telefonia-Diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        await using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create, false, Encoding.UTF8);

        await AddTextAsync(archive, "sistema.txt", BuildSystemInformation(), cancellationToken).ConfigureAwait(false);
        var integrity = await maintenance.CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
        await AddTextAsync(archive, "integridade-sqlite.txt", integrity.Message, cancellationToken).ConfigureAwait(false);

        var safeSettings = settings.Current.WithSafeSecretsRemoved();
        await AddTextAsync(
            archive,
            "configuracao-sem-segredos.json",
            JsonSerializer.Serialize(safeSettings, DiagnosticJsonOptions),
            cancellationToken).ConfigureAwait(false);

        foreach (var logPath in Directory.EnumerateFiles(paths.LogDirectory, "*.log")
                     .OrderByDescending(File.GetLastWriteTimeUtc)
                     .Take(3))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var log = await File.ReadAllTextAsync(logPath, cancellationToken).ConfigureAwait(false);
            await AddTextAsync(
                archive,
                Path.Combine("logs-sanitizados", Path.GetFileName(logPath)).Replace('\\', '/'),
                SensitiveDataSanitizer.Sanitize(log) ?? string.Empty,
                cancellationToken).ConfigureAwait(false);
        }

        return target;
    }

    private static object BuildSystemInformation() => new
    {
        Produto = "SCMJF Telefonia",
        Versao = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "desconhecida",
        Sistema = Environment.OSVersion.VersionString,
        Arquitetura = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
        Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        Usuario = Environment.UserName,
        Maquina = Environment.MachineName,
        GeradoEmUtc = DateTimeOffset.UtcNow
    };

    private static async Task AddTextAsync(ZipArchive archive, string entryName, object content, CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(
            Convert.ToString(content, System.Globalization.CultureInfo.InvariantCulture).AsMemory(),
            cancellationToken).ConfigureAwait(false);
    }
}

file static class SettingsDiagnosticExtensions
{
    public static object WithSafeSecretsRemoved(this TelefoniaSettings value) => new
    {
        value.ListenAddress,
        value.Port,
        value.ReceiverAddress,
        value.StartWithWindows,
        value.StartMinimized,
        value.MinimizeToTray,
        value.PopupSoundEnabled,
        CustomPopupSoundConfigured = !string.IsNullOrWhiteSpace(value.PopupSoundPath),
        value.PopupDurationSeconds,
        value.Theme,
        value.RequireToken,
        TokenConfigured = value.ReceiverTokenConfigured,
        value.CorrelationWindowHours,
        value.LogRetentionDays,
        value.AutomaticDailyBackup,
        value.BackupRetentionDays,
        value.DurationFormat,
        value.OracleCatalogEnabled,
        OracleEndpointConfigured = !string.IsNullOrWhiteSpace(value.OracleDataSource),
        OracleUserConfigured = !string.IsNullOrWhiteSpace(value.OracleUserId),
        value.OraclePasswordConfigured
    };
}
