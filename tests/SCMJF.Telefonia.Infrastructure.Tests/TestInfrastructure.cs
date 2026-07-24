using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

internal sealed class TemporaryApplicationDirectory : IDisposable
{
    private static readonly string TestContainer = Path.Combine(
        Path.GetTempPath(),
        "SCMJF.Telefonia.Infrastructure.Tests");

    private bool _disposed;

    public TemporaryApplicationDirectory()
    {
        DirectoryPath = Path.Combine(TestContainer, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        Paths = new ApplicationPaths(DirectoryPath);
    }

    public string DirectoryPath { get; }

    public ApplicationPaths Paths { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!Directory.Exists(DirectoryPath))
        {
            return;
        }

        EnsureSafeCleanupTarget();
        // Microsoft.Data.Sqlite uses connection pooling by default. Disposed contexts may
        // therefore keep a Windows file handle alive until the pool is explicitly cleared.
        SqliteConnection.ClearAllPools();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(DirectoryPath, recursive: true);
                return;
            }
            catch (Exception exception) when (
                attempt < 5 && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(attempt * 50));
            }
        }
    }

    private void EnsureSafeCleanupTarget()
    {
        var container = Path.GetFullPath(TestContainer)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(DirectoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var leaf = Path.GetFileName(target);

        if (!target.StartsWith(container, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(leaf, "N", out _))
        {
            throw new InvalidOperationException($"Caminho temporário inseguro para remoção: {target}");
        }
    }
}

internal static class TestDatabase
{
    public static async Task<TestDbContextFactory> CreateAsync(ApplicationPaths paths)
    {
        paths.EnsureCreated();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = paths.DatabasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
            .UseSqlite(connectionString)
            .Options;
        var factory = new TestDbContextFactory(options);

        await using var db = await factory.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
        return factory;
    }
}

internal sealed class TestDbContextFactory(DbContextOptions<TelefoniaDbContext> options)
    : IDbContextFactory<TelefoniaDbContext>
{
    public TelefoniaDbContext CreateDbContext() => new(options);

    public Task<TelefoniaDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }
}

internal sealed class RecordingNotificationPublisher : ICallNotificationPublisher
{
    private readonly List<CallNotification> _notifications = [];

    public IReadOnlyList<CallNotification> Notifications => _notifications;

    public ValueTask PublishAsync(
        CallNotification notification,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _notifications.Add(notification);
        return ValueTask.CompletedTask;
    }
}
