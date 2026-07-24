using Microsoft.Data.Sqlite;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.Infrastructure.Maintenance;

public sealed class SqliteMaintenanceService(ApplicationPaths paths) : IDatabaseMaintenanceService, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<string> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            paths.EnsureCreated();
            if (!File.Exists(paths.DatabasePath))
            {
                throw new FileNotFoundException("O banco de dados ainda não foi criado.", paths.DatabasePath);
            }

            var destinationPath = Path.Combine(paths.BackupDirectory, $"telefonia-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            await using var source = new SqliteConnection(BuildConnectionString(paths.DatabasePath, true));
            await using var destination = new SqliteConnection(BuildConnectionString(destinationPath));
            await source.OpenAsync(cancellationToken).ConfigureAwait(false);
            await destination.OpenAsync(cancellationToken).ConfigureAwait(false);
            source.BackupDatabase(destination);
            return destinationPath;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IntegrityCheckResult> CheckIntegrityAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(paths.DatabasePath))
        {
            return new IntegrityCheckResult(false, "O banco de dados ainda não existe.");
        }

        try
        {
            await using var connection = new SqliteConnection(BuildConnectionString(paths.DatabasePath, true));
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            var result = Convert.ToString(
                await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
                System.Globalization.CultureInfo.InvariantCulture);
            var valid = string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase);
            return new IntegrityCheckResult(valid, valid ? "Integridade do SQLite verificada." : result ?? "Falha desconhecida na verificação.");
        }
        catch (SqliteException exception)
        {
            return new IntegrityCheckResult(false, $"Não foi possível verificar o banco: {exception.SqliteErrorCode}.");
        }
    }

    public async Task PrepareRestoreAsync(string backupPath, bool confirmed, CancellationToken cancellationToken = default)
    {
        if (!confirmed)
        {
            throw new InvalidOperationException("A restauração exige confirmação explícita.");
        }

        var resolvedBackup = Path.GetFullPath(backupPath);
        if (!File.Exists(resolvedBackup))
        {
            throw new FileNotFoundException("O arquivo de backup informado não existe.", resolvedBackup);
        }

        if (PathsEqual(resolvedBackup, paths.DatabasePath) ||
            PathsEqual(resolvedBackup, paths.PendingRestorePath))
        {
            throw new InvalidOperationException("Selecione um backup criado pelo aplicativo, não o banco ativo nem a restauração pendente.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            paths.EnsureCreated();
            var temporary = paths.PendingRestorePath + ".tmp";
            try
            {
                File.Copy(resolvedBackup, temporary, true);
                await ValidateDatabaseFileAsync(temporary, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, paths.PendingRestorePath, true);
            }
            finally
            {
                DeleteIfExists(temporary);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ApplyPendingRestoreAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            paths.EnsureCreated();
            if (!File.Exists(paths.PendingRestorePath))
            {
                return false;
            }

            try
            {
                await ValidateDatabaseFileAsync(paths.PendingRestorePath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidDataException or SqliteException)
            {
                var quarantinePath = Path.Combine(
                    paths.DataDirectory,
                    $"telefonia.restore.invalid-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
                File.Move(paths.PendingRestorePath, quarantinePath, true);
                throw new InvalidDataException(
                    $"A restauração pendente era inválida e foi movida para quarentena: {quarantinePath}",
                    exception);
            }
            string? preventiveBackup = null;
            if (File.Exists(paths.DatabasePath))
            {
                preventiveBackup = Path.Combine(
                    paths.BackupDirectory,
                    $"antes-restauracao-{DateTime.Now:yyyyMMdd-HHmmss}.db");
                await BackupDatabaseAsync(
                    paths.DatabasePath,
                    preventiveBackup,
                    cancellationToken).ConfigureAwait(false);
            }

            try
            {
                SqliteConnection.ClearAllPools();
                DeleteIfExists(paths.DatabasePath + "-wal");
                DeleteIfExists(paths.DatabasePath + "-shm");
                File.Move(paths.PendingRestorePath, paths.DatabasePath, true);
                return true;
            }
            catch
            {
                SqliteConnection.ClearAllPools();
                if (preventiveBackup is not null && File.Exists(preventiveBackup))
                {
                    DeleteIfExists(paths.DatabasePath + "-wal");
                    DeleteIfExists(paths.DatabasePath + "-shm");
                    File.Copy(preventiveBackup, paths.DatabasePath, true);
                }

                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<int> ApplyRetentionAsync(int retentionDays, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(retentionDays, 1);

        paths.EnsureCreated();
        var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(paths.BackupDirectory, "*.db", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.GetLastWriteTimeUtc(file) < cutoff)
            {
                File.Delete(file);
                removed++;
            }
        }

        return Task.FromResult(removed);
    }

    private static async Task ValidateDatabaseFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(BuildConnectionString(path, true));
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        var result = Convert.ToString(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("O backup selecionado não é um banco SQLite íntegro.");
        }

        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
              AND name IN ('__EFMigrationsHistory', 'Devices', 'RawEvents', 'Calls', 'HoldIntervals', 'Contacts', 'CommandAudit');
            """;
        var tableCount = Convert.ToInt32(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);
        if (tableCount != 7)
        {
            throw new InvalidDataException("O arquivo selecionado não possui a estrutura esperada do SCMJF Telefonia.");
        }
    }

    private static string BuildConnectionString(string path, bool readOnly = false)
        => new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true
        }.ToString();

    private static async Task BackupDatabaseAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        await using var source = new SqliteConnection(BuildConnectionString(sourcePath, true));
        await using var destination = new SqliteConnection(BuildConnectionString(destinationPath));
        await source.OpenAsync(cancellationToken).ConfigureAwait(false);
        await destination.OpenAsync(cancellationToken).ConfigureAwait(false);
        source.BackupDatabase(destination);
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public void Dispose() => _gate.Dispose();
}
