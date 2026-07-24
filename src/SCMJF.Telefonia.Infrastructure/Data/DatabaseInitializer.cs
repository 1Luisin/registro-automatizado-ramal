using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Infrastructure.Data;

public sealed class DatabaseInitializer(
    IDbContextFactory<TelefoniaDbContext> factory,
    TimeProvider timeProvider,
    ILogger<DatabaseInitializer> logger) : IDatabaseInitializer
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        logger.LogInformation("Aplicando migrations do banco local");
        await db.Database.MigrateAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=ON;", cancellationToken);

        if (!await db.Devices.AnyAsync(cancellationToken))
        {
            var now = timeProvider.GetUtcNow();
            db.Devices.Add(new Device
            {
                Id = Guid.Parse("805e0c22-913e-4000-8000-000000002199"),
                Name = "Yealink STJF-2199",
                MacAddress = "805E0C22913E",
                IpAddress = "172.18.93.168",
                AllowedSourceIp = "172.18.93.168",
                LocalExtension = "STJF-2199",
                Model = "SIP-T23G",
                Firmware = "44.84.200.8",
                RegistrationStatus = DeviceRegistrationStatus.Unknown,
                IsEnabled = true,
                AnswerCommand = "ANSWER",
                RejectCommand = "CANCEL",
                EndCommand = "CALLEND",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Cadastro inicial do Yealink STJF-2199 criado sem credenciais");
        }
    }
}
