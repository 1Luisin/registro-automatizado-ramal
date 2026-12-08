using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Oracle;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class OracleServiceOrderSynchronizerTests
{
    [Fact]
    public async Task SuccessfulWriteStoresOracleServiceOrderAndMappedRequest()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var recordId = await SeedRecordAsync(factory);
        var writer = new StubOracleServiceOrderWriter(
            new OracleServiceOrderWriteResult(987654, 863980, AlreadyExisted: false));
        var synchronizer = CreateSynchronizer(factory, writer);

        var result = await synchronizer.SynchronizeAsync(recordId);

        Assert.Equal(OracleServiceOrderSyncStatuses.Synchronized, result.Status);
        Assert.Equal(987654, result.ServiceOrderId);
        Assert.Equal(863980, result.ServiceItemId);
        Assert.NotNull(writer.Request);
        Assert.Equal("M046328", writer.Request.RegistrationCode);
        Assert.Equal(12, writer.Request.SectorCode);
        Assert.Equal(408, writer.Request.LocalityCode);
        Assert.Equal(29, writer.Request.OfficeCode);
        Assert.Equal("F19033", writer.Request.OperatorUserCode);

        await using var db = await factory.CreateDbContextAsync();
        var stored = await db.CallServiceRecords.SingleAsync(value => value.Id == recordId);
        Assert.Equal(OracleServiceOrderSyncStatuses.Synchronized, stored.OracleSyncStatus);
        Assert.Equal(987654, stored.OracleServiceOrderId);
        Assert.Equal(863980, stored.OracleServiceItemId);
        Assert.Equal(1, stored.OracleSyncAttemptCount);
        Assert.NotNull(stored.OracleSyncedAtUtc);
        Assert.Null(stored.OracleSyncError);
    }

    [Fact]
    public async Task TemporaryOracleFailureKeepsRecordPendingForAutomaticRetry()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var recordId = await SeedRecordAsync(factory);
        var writer = new StubOracleServiceOrderWriter(new TimeoutException("Oracle indisponível"));
        var synchronizer = CreateSynchronizer(factory, writer);

        var result = await synchronizer.SynchronizeAsync(recordId);

        Assert.Equal(OracleServiceOrderSyncStatuses.Pending, result.Status);
        await using var db = await factory.CreateDbContextAsync();
        var stored = await db.CallServiceRecords.SingleAsync(value => value.Id == recordId);
        Assert.Equal(OracleServiceOrderSyncStatuses.Pending, stored.OracleSyncStatus);
        Assert.Equal(1, stored.OracleSyncAttemptCount);
        Assert.Contains("Oracle indisponível", stored.OracleSyncError, StringComparison.Ordinal);
        Assert.Null(stored.OracleServiceOrderId);
    }

    [Fact]
    public async Task OracleValidationFailureRejectsRecordWithoutRetryingIt()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var recordId = await SeedRecordAsync(factory);
        var writer = new StubOracleServiceOrderWriter(
            new OracleServiceOrderValidationException("Matrícula inativa no Oracle."));
        var synchronizer = CreateSynchronizer(factory, writer);

        var result = await synchronizer.SynchronizeAsync(recordId);

        Assert.Equal(OracleServiceOrderSyncStatuses.Rejected, result.Status);
        await using var db = await factory.CreateDbContextAsync();
        var stored = await db.CallServiceRecords.SingleAsync(value => value.Id == recordId);
        Assert.Equal(OracleServiceOrderSyncStatuses.Rejected, stored.OracleSyncStatus);
        Assert.Equal(1, stored.OracleSyncAttemptCount);
        Assert.Equal("Matrícula inativa no Oracle.", stored.OracleSyncError);
        Assert.Null(stored.OracleServiceOrderId);
    }

    private static OracleServiceOrderSynchronizer CreateSynchronizer(
        TestDbContextFactory factory,
        IOracleServiceOrderWriter writer)
        => new(
            factory,
            new StubSettingsStore(),
            new StubSecretStore("senha-teste"),
            writer,
            TimeProvider.System,
            NullLogger<OracleServiceOrderSynchronizer>.Instance);

    private static async Task<Guid> SeedRecordAsync(TestDbContextFactory factory)
    {
        var now = DateTimeOffset.UtcNow;
        var device = new Device
        {
            Name = "Yealink STJF-2199",
            MacAddress = "805EC022913E",
            IpAddress = "172.18.93.168",
            LocalExtension = "STJF-2199",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var call = new Call
        {
            DeviceId = device.Id,
            CallId = "test-call",
            Direction = CallDirection.Incoming,
            Status = CallStatus.Finished,
            RemoteExtension = "2197",
            StartedAtUtc = now.AddMinutes(-5),
            TerminatedAtUtc = now,
            CreatedAtUtc = now.AddMinutes(-5),
            UpdatedAtUtc = now
        };
        var record = new CallServiceRecord
        {
            CallId = call.Id,
            Registration = "M046328 - DAVID CORREIA GOMES",
            Sector = "12 - TECNOLOGIA",
            AttendanceType = "ANYDESK",
            IpOrCode = "123.456",
            Report = "Usuário sem acesso",
            Locality = "408 - ANTIGA SALA DA TECNOLOGIA",
            Service = OracleTelephoneServiceOrderRules.OrderTypeLabel,
            PerformedService = "Acesso restabelecido",
            OracleSyncStatus = OracleServiceOrderSyncStatuses.Pending,
            OracleIntegrationKey = "SCMJF:test-call",
            OracleOperatorUser = "F19033",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await using var db = await factory.CreateDbContextAsync();
        db.Devices.Add(device);
        db.Calls.Add(call);
        db.CallServiceRecords.Add(record);
        await db.SaveChangesAsync();
        return record.Id;
    }

    private sealed class StubSettingsStore : ISettingsStore
    {
        public TelefoniaSettings Current { get; private set; } = new()
        {
            OracleCatalogEnabled = true,
            OracleServiceOrderWriteEnabled = true,
            OracleDataSource = "bd01:1521/prd",
            OracleUserId = "DBAMV",
            OracleDefaultOfficeId = 29
        };

        public Task<TelefoniaSettings> LoadAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Current);

        public Task SaveAsync(TelefoniaSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class StubSecretStore(string? secret) : ISecretStore
    {
        public Task SaveAsync(string key, string value, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(secret);

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(secret is not null);

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class StubOracleServiceOrderWriter : IOracleServiceOrderWriter
    {
        private readonly OracleServiceOrderWriteResult? _result;
        private readonly Exception? _exception;

        public StubOracleServiceOrderWriter(OracleServiceOrderWriteResult result) => _result = result;

        public StubOracleServiceOrderWriter(Exception exception) => _exception = exception;

        public OracleServiceOrderRequest? Request { get; private set; }

        public Task<OracleServiceOrderWriteResult> WriteAsync(
            string dataSource,
            string userId,
            string password,
            OracleServiceOrderRequest request,
            CancellationToken cancellationToken = default)
        {
            Request = request;
            if (_exception is not null)
            {
                return Task.FromException<OracleServiceOrderWriteResult>(_exception);
            }

            return Task.FromResult(_result!);
        }
    }
}
