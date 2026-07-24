using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.Infrastructure.Data;

public sealed class TelefoniaDbContextFactory : IDesignTimeDbContextFactory<TelefoniaDbContext>
{
    public TelefoniaDbContext CreateDbContext(string[] args)
    {
        var paths = new ApplicationPaths();
        var databasePath = Environment.GetEnvironmentVariable("SCMJF_TELEFONIA_DESIGN_DB");
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            paths.EnsureCreated();
            databasePath = paths.DatabasePath;
        }
        var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
            .UseSqlite(
                $"Data Source={databasePath};Foreign Keys=True",
                sqlite => sqlite.MigrationsAssembly(typeof(TelefoniaDbContext).Assembly.FullName))
            .Options;
        return new TelefoniaDbContext(options);
    }
}
