using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class OracleServiceOrderSyncMigrationTests
{
    [Fact]
    public async Task MigrationPreservesExistingPostCallRecordsAsNotRequested()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = CreateUninitializedFactory(temporary);
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261203170325_AddCallServiceRecords", cancellationToken);
            await SeedLegacyRecordAsync(db, cancellationToken);
            await migrator.MigrateAsync(cancellationToken: cancellationToken);
        }

        await using var verification = await factory.CreateDbContextAsync(cancellationToken);
        var record = await verification.CallServiceRecords.AsNoTracking().SingleAsync(cancellationToken);

        Assert.Equal(OracleServiceOrderSyncStatuses.NotRequested, record.OracleSyncStatus);
        Assert.Equal(0, record.OracleSyncAttemptCount);
        Assert.Null(record.OracleIntegrationKey);
        Assert.Null(record.OracleServiceOrderId);
        Assert.Null(record.OracleServiceItemId);
        Assert.Empty(record.Locality);
    }

    private static async Task SeedLegacyRecordAsync(
        TelefoniaDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Devices" (
                "Id", "Name", "MacAddress", "IpAddress", "LocalExtension",
                "RegistrationStatus", "IsEnabled", "AnswerCommand", "RejectCommand",
                "EndCommand", "SpeakerCommand", "OkCommand", "HoldCommand", "ResumeCommand",
                "CreatedAtUtc", "UpdatedAtUtc")
            VALUES (
                'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Yealink legado', '805E0C22913E',
                '172.18.93.168', 'STJF-2199', 0, 1, 'ANSWER', 'CANCEL', 'CALLEND',
                'SPEAKER', 'OK', 'F_HOLD', 'F2', 638899200000000000, 638899200000000000);
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Calls" (
                "Id", "DeviceId", "CallId", "CorrelationOccurrence", "Direction", "Status",
                "RingDurationSeconds", "ConnectedDurationSeconds", "HoldDurationSeconds",
                "TalkDurationSeconds", "TotalDurationSeconds", "WasTransferred", "TransferType",
                "CreatedAtUtc", "UpdatedAtUtc")
            VALUES (
                'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
                'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'legacy-call', 1, 0, 6,
                2, 60, 0, 60, 62, 0, 0, 638899200000000000, 638899200000000000);
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "CallServiceRecords" (
                "Id", "CallId", "Registration", "Sector", "AttendanceType", "IpOrCode",
                "Report", "Service", "PerformedService", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES (
                'cccccccc-cccc-cccc-cccc-cccccccccccc',
                'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'M046328 - DAVID CORREIA GOMES',
                '12 - TECNOLOGIA', 'Somente atendimento por voz.', NULL, 'Relato legado',
                '779 - TI - SOFTWARES E SISTEMAS', 'Serviço legado',
                638899200000000000, 638899200000000000);
            """,
            cancellationToken);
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
