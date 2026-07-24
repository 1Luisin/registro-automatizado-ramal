using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.Infrastructure.Maintenance;

public sealed class AutomaticBackupService(
    IDatabaseMaintenanceService maintenance,
    ISettingsStore settings,
    ApplicationPaths paths,
    ILogger<AutomaticBackupService> logger) : BackgroundService
{
    private DateOnly? _lastBackupDate;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        await TryBackupAsync(stoppingToken).ConfigureAwait(false);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await TryBackupAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task TryBackupAsync(CancellationToken cancellationToken)
    {
        var current = settings.Current;
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (!current.AutomaticDailyBackup)
        {
            return;
        }

        try
        {
            if (_lastBackupDate is null && HasBackupForDate(paths.BackupDirectory, today))
            {
                _lastBackupDate = today;
            }

            if (_lastBackupDate == today)
            {
                return;
            }

            var backup = await maintenance.CreateBackupAsync(cancellationToken).ConfigureAwait(false);
            await maintenance.ApplyRetentionAsync(current.BackupRetentionDays, cancellationToken).ConfigureAwait(false);
            _lastBackupDate = today;
            logger.LogInformation("Backup automático concluído em {BackupPath}", backup);
        }
        catch (FileNotFoundException)
        {
            logger.LogDebug("Backup adiado porque o banco ainda não existe.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Backup automático falhou: {Error}", Security.SensitiveDataSanitizer.SanitizeException(exception));
        }
    }

    internal static bool HasBackupForDate(string backupDirectory, DateOnly date)
    {
        if (!Directory.Exists(backupDirectory))
        {
            return false;
        }

        return Directory.EnumerateFiles(backupDirectory, "telefonia-*.db", SearchOption.TopDirectoryOnly)
            .Any(path => DateOnly.FromDateTime(File.GetLastWriteTime(path)) == date);
    }
}
