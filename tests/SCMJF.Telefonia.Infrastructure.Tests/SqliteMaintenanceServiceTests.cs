using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Maintenance;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class SqliteMaintenanceServiceTests
{
    [Fact]
    public void DailyBackupDetectionPreventsDuplicateBackupAfterApplicationRestart()
    {
        using var temporary = new TemporaryApplicationDirectory();
        temporary.Paths.EnsureCreated();
        var backup = Path.Combine(temporary.Paths.BackupDirectory, "telefonia-20260724-100000.db");
        File.WriteAllBytes(backup, [1]);
        var today = DateOnly.FromDateTime(DateTime.Now);
        File.SetLastWriteTime(backup, DateTime.Now);

        Assert.True(AutomaticBackupService.HasBackupForDate(temporary.Paths.BackupDirectory, today));
        Assert.False(AutomaticBackupService.HasBackupForDate(temporary.Paths.BackupDirectory, today.AddDays(-1)));
    }

    [Fact]
    public async Task BackupIntegrityRestoreAndRetentionWorkWithFileDatabase()
    {
        using var temporary = new TemporaryApplicationDirectory();
        temporary.Paths.EnsureCreated();
        await CreateSampleDatabaseAsync(temporary.Paths.DatabasePath, "original");
        using var maintenance = new SqliteMaintenanceService(temporary.Paths);

        var integrity = await maintenance.CheckIntegrityAsync();
        var backupPath = await maintenance.CreateBackupAsync();

        Assert.True(integrity.IsValid, integrity.Message);
        Assert.True(File.Exists(backupPath));
        Assert.Equal("original", await ReadValueAsync(backupPath));

        await WriteValueAsync(temporary.Paths.DatabasePath, "alterado");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            maintenance.PrepareRestoreAsync(backupPath, confirmed: false));
        Assert.Equal("alterado", await ReadValueAsync(temporary.Paths.DatabasePath));

        await maintenance.PrepareRestoreAsync(backupPath, confirmed: true);
        Assert.True(File.Exists(temporary.Paths.PendingRestorePath));
        Assert.Equal("alterado", await ReadValueAsync(temporary.Paths.DatabasePath));

        Assert.True(await maintenance.ApplyPendingRestoreAsync());
        Assert.Equal("original", await ReadValueAsync(temporary.Paths.DatabasePath));
        Assert.NotEmpty(Directory.GetFiles(temporary.Paths.BackupDirectory, "antes-restauracao-*.db"));
        Assert.False(await maintenance.ApplyPendingRestoreAsync());

        var expired = Path.Combine(temporary.Paths.BackupDirectory, "expirado.db");
        var recent = Path.Combine(temporary.Paths.BackupDirectory, "recente.db");
        await File.WriteAllBytesAsync(expired, [1, 2, 3]);
        await File.WriteAllBytesAsync(recent, [4, 5, 6]);
        File.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddDays(-31));
        File.SetLastWriteTimeUtc(recent, DateTime.UtcNow.AddDays(-2));

        var removed = await maintenance.ApplyRetentionAsync(30);

        Assert.Equal(1, removed);
        Assert.False(File.Exists(expired));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(backupPath));
    }

    [Fact]
    public async Task RestoreRejectsIntactSqliteFileFromAnotherApplication()
    {
        using var temporary = new TemporaryApplicationDirectory();
        temporary.Paths.EnsureCreated();
        await CreateSampleDatabaseAsync(temporary.Paths.DatabasePath, "original");
        var foreignDatabase = Path.Combine(temporary.Paths.RootDirectory, "foreign.db");
        await using (var connection = new SqliteConnection($"Data Source={foreignDatabase}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE OtherApplication (Id INTEGER PRIMARY KEY);";
            await command.ExecuteNonQueryAsync();
        }

        using var maintenance = new SqliteMaintenanceService(temporary.Paths);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            maintenance.PrepareRestoreAsync(foreignDatabase, confirmed: true));

        Assert.Contains("estrutura esperada", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("original", await ReadValueAsync(temporary.Paths.DatabasePath));
    }

    [Fact]
    public async Task RestorePreparationRejectsTheActiveDatabaseItself()
    {
        using var temporary = new TemporaryApplicationDirectory();
        temporary.Paths.EnsureCreated();
        await CreateSampleDatabaseAsync(temporary.Paths.DatabasePath, "original");
        using var maintenance = new SqliteMaintenanceService(temporary.Paths);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            maintenance.PrepareRestoreAsync(temporary.Paths.DatabasePath, confirmed: true));

        Assert.Contains("banco ativo", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(temporary.Paths.PendingRestorePath));
        Assert.Equal("original", await ReadValueAsync(temporary.Paths.DatabasePath));
    }

    [Fact]
    public async Task InvalidPendingRestoreIsQuarantinedWithoutChangingCurrentDatabase()
    {
        using var temporary = new TemporaryApplicationDirectory();
        temporary.Paths.EnsureCreated();
        await CreateSampleDatabaseAsync(temporary.Paths.DatabasePath, "original");
        await File.WriteAllBytesAsync(temporary.Paths.PendingRestorePath, [1, 2, 3, 4]);
        using var maintenance = new SqliteMaintenanceService(temporary.Paths);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            maintenance.ApplyPendingRestoreAsync());

        Assert.Contains("quarentena", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(temporary.Paths.PendingRestorePath));
        Assert.Single(Directory.GetFiles(temporary.Paths.DataDirectory, "telefonia.restore.invalid-*.db"));
        Assert.Equal("original", await ReadValueAsync(temporary.Paths.DatabasePath));
        Assert.False(await maintenance.ApplyPendingRestoreAsync());
    }

    private static async Task CreateSampleDatabaseAsync(string databasePath, string value)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
            .UseSqlite(
                connectionString,
                sqlite => sqlite.MigrationsAssembly(typeof(TelefoniaDbContext).Assembly.FullName))
            .Options;

        await using var db = new TelefoniaDbContext(options);
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE Sample (Id INTEGER PRIMARY KEY, Value TEXT NOT NULL);");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Sample (Id, Value) VALUES (1, {value});");
    }

    private static async Task WriteValueAsync(string databasePath, string value)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Sample SET Value = $value WHERE Id = 1;";
        command.Parameters.AddWithValue("$value", value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ReadValueAsync(string databasePath)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Sample WHERE Id = 1;";
        return Assert.IsType<string>(await command.ExecuteScalarAsync());
    }
}
