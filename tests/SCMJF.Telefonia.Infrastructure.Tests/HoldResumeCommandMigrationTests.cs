using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class HoldResumeCommandMigrationTests
{
    [Fact]
    public async Task MigrationAddsSafeDefaultsToExistingDevices()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = CreateUninitializedFactory(temporary);
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20260724194732_InitialCreate", cancellationToken);

            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "Devices" (
                    "Id", "Name", "MacAddress", "IpAddress", "LocalExtension", "Model",
                    "RegistrationStatus", "IsEnabled", "AllowedSourceIp",
                    "AnswerCommand", "RejectCommand", "EndCommand", "SpeakerCommand", "OkCommand",
                    "CreatedAtUtc", "UpdatedAtUtc")
                VALUES (
                    'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
                    'Yealink legado',
                    '805E0C22913E',
                    '172.18.93.168',
                    'STJF-2199',
                    'SIP-T23G',
                    0,
                    1,
                    '172.18.93.168',
                    'ANSWER',
                    'CANCEL',
                    'CALLEND',
                    'SPEAKER',
                    'OK',
                    638893920000000000,
                    638893920000000000);
                """,
                cancellationToken);

            await migrator.MigrateAsync(cancellationToken: cancellationToken);
        }

        await using var verification = await factory.CreateDbContextAsync(cancellationToken);
        var device = await verification.Devices.AsNoTracking().SingleAsync(cancellationToken);

        Assert.Equal("F_HOLD", device.HoldCommand);
        Assert.Equal("L1", device.ResumeCommand);
        Assert.Equal("ANSWER", device.AnswerCommand);
        Assert.Equal("CALLEND", device.EndCommand);
    }

    private static TestDbContextFactory CreateUninitializedFactory(TemporaryApplicationDirectory temporary)
    {
        temporary.Paths.EnsureCreated();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = temporary.Paths.DatabasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<TelefoniaDbContext>()
            .UseSqlite(connectionString)
            .Options;
        return new TestDbContextFactory(options);
    }
}
