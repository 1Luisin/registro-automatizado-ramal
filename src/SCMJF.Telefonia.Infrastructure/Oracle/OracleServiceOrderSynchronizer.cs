using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Security;

namespace SCMJF.Telefonia.Infrastructure.Oracle;

public sealed class OracleServiceOrderSynchronizer(
    IDbContextFactory<TelefoniaDbContext> dbFactory,
    ISettingsStore settingsStore,
    ISecretStore secretStore,
    IOracleServiceOrderWriter writer,
    TimeProvider timeProvider,
    ILogger<OracleServiceOrderSynchronizer> logger)
    : BackgroundService, IOracleServiceOrderSynchronizer
{
    private static readonly TimeZoneInfo BusinessTimeZone = ResolveTimeZone();
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<OracleServiceOrderSyncResult> SynchronizeAsync(
        Guid callServiceRecordId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SynchronizeCoreAsync(callServiceRecordId, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RetryPendingAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "Falha ao processar fila de OS Oracle: {Error}",
                    SensitiveDataSanitizer.SanitizeException(exception));
            }

            await Task.Delay(RetryInterval, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RetryPendingAsync(CancellationToken cancellationToken)
    {
        if (!settingsStore.Current.OracleServiceOrderWriteEnabled)
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ids = await db.CallServiceRecords.AsNoTracking()
            .Where(value => value.OracleSyncStatus == OracleServiceOrderSyncStatuses.Pending)
            .OrderBy(value => value.OracleSyncAttemptedAtUtc)
            .ThenBy(value => value.CreatedAtUtc)
            .Select(value => value.Id)
            .Take(10)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var id in ids)
        {
            await SynchronizeAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<OracleServiceOrderSyncResult> SynchronizeCoreAsync(
        Guid recordId,
        CancellationToken cancellationToken)
    {
        if (!settingsStore.Current.OracleServiceOrderWriteEnabled)
        {
            return new OracleServiceOrderSyncResult(OracleServiceOrderSyncStatuses.NotRequested);
        }

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await db.CallServiceRecords.SingleOrDefaultAsync(
            value => value.Id == recordId,
            cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return new OracleServiceOrderSyncResult(
                OracleServiceOrderSyncStatuses.Rejected,
                Message: "Registro local do atendimento não foi encontrado.");
        }
        if (record.OracleSyncStatus == OracleServiceOrderSyncStatuses.Synchronized &&
            record.OracleServiceOrderId is not null)
        {
            return new OracleServiceOrderSyncResult(
                OracleServiceOrderSyncStatuses.Synchronized,
                record.OracleServiceOrderId);
        }

        var call = await db.Calls.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == record.CallId,
            cancellationToken).ConfigureAwait(false);
        if (call is null)
        {
            return await RejectAsync(db, record, "Ligação local não encontrada.", cancellationToken)
                .ConfigureAwait(false);
        }
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == call.DeviceId,
            cancellationToken).ConfigureAwait(false);
        if (device is null)
        {
            return await RejectAsync(db, record, "Telefone associado à ligação não encontrado.", cancellationToken)
                .ConfigureAwait(false);
        }

        var password = await secretStore.GetAsync(
            OracleCatalogCredentials.PasswordSecretKey,
            cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(password))
        {
            return await KeepPendingAsync(db, record, "Credencial Oracle não configurada.", cancellationToken)
                .ConfigureAwait(false);
        }

        record.OracleSyncAttemptCount++;
        record.OracleSyncAttemptedAtUtc = timeProvider.GetUtcNow();
        record.OracleSyncError = null;
        record.OracleSyncStatus = OracleServiceOrderSyncStatuses.Pending;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var request = CreateRequest(record, call, device.Name, settingsStore.Current.OracleDefaultOfficeId);
            var result = await writer.WriteAsync(
                settingsStore.Current.OracleDataSource,
                settingsStore.Current.OracleUserId,
                password,
                request,
                cancellationToken).ConfigureAwait(false);
            record.OracleServiceOrderId = result.ServiceOrderId;
            record.OracleSyncStatus = OracleServiceOrderSyncStatuses.Synchronized;
            record.OracleSyncedAtUtc = timeProvider.GetUtcNow();
            record.OracleSyncError = null;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation(
                "Atendimento local {RecordId} sincronizado com a OS Oracle {ServiceOrderId}",
                record.Id,
                result.ServiceOrderId);
            return new OracleServiceOrderSyncResult(
                OracleServiceOrderSyncStatuses.Synchronized,
                result.ServiceOrderId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OracleServiceOrderValidationException exception)
        {
            return await RejectAsync(db, record, exception.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            var safe = SensitiveDataSanitizer.SanitizeException(exception);
            logger.LogWarning(
                "Oracle indisponível para o atendimento local {RecordId}: {Error}",
                record.Id,
                safe);
            return await KeepPendingAsync(db, record, safe, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<OracleServiceOrderSyncResult> RejectAsync(
        TelefoniaDbContext db,
        CallServiceRecord record,
        string message,
        CancellationToken cancellationToken)
    {
        record.OracleSyncStatus = OracleServiceOrderSyncStatuses.Rejected;
        record.OracleSyncError = Truncate(message, 1000);
        record.OracleSyncAttemptedAtUtc ??= timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new OracleServiceOrderSyncResult(
            OracleServiceOrderSyncStatuses.Rejected,
            Message: record.OracleSyncError);
    }

    private async Task<OracleServiceOrderSyncResult> KeepPendingAsync(
        TelefoniaDbContext db,
        CallServiceRecord record,
        string message,
        CancellationToken cancellationToken)
    {
        record.OracleSyncStatus = OracleServiceOrderSyncStatuses.Pending;
        record.OracleSyncError = Truncate(message, 1000);
        record.OracleSyncAttemptedAtUtc ??= timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new OracleServiceOrderSyncResult(
            OracleServiceOrderSyncStatuses.Pending,
            Message: "Atendimento salvo localmente; o envio ao Oracle será repetido automaticamente.");
    }

    private static OracleServiceOrderRequest CreateRequest(
        CallServiceRecord record,
        Call call,
        string deviceName,
        int officeCode)
    {
        var registrationCode = ParseTextCode(record.Registration, "matrícula");
        var sectorCode = ParseNumericCode(record.Sector, "setor");
        var serviceCode = ParseNumericCode(record.Service, "serviço");
        var operatorCode = string.IsNullOrWhiteSpace(record.OracleOperatorUser)
            ? NormalizeOperator(Environment.UserName)
            : NormalizeOperator(record.OracleOperatorUser);
        var integrationKey = string.IsNullOrWhiteSpace(record.OracleIntegrationKey)
            ? $"SCMJF:{record.CallId:N}"
            : record.OracleIntegrationKey;
        return new OracleServiceOrderRequest(
            integrationKey,
            registrationCode,
            sectorCode,
            serviceCode,
            officeCode,
            operatorCode,
            record.Report,
            record.AttendanceType,
            record.IpOrCode,
            record.PerformedService,
            call.RemoteExtension ?? string.Empty,
            deviceName,
            call.Direction == CallDirection.Incoming ? "Recebida" : "Efetuada",
            ToBusinessDateTime(call.StartedAtUtc ?? record.CreatedAtUtc),
            ToBusinessDateTime(call.TerminatedAtUtc ?? record.UpdatedAtUtc));
    }

    internal static string ParseTextCode(string value, string label)
    {
        var code = value.Split(" - ", 2, StringSplitOptions.TrimEntries)[0].Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new OracleServiceOrderValidationException($"Não foi possível identificar o código de {label}.");
        }
        return code;
    }

    internal static int ParseNumericCode(string value, string label)
    {
        var code = ParseTextCode(value, label);
        if (!int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result <= 0)
        {
            throw new OracleServiceOrderValidationException($"O código de {label} não é numérico ou válido.");
        }
        return result;
    }

    internal static string NormalizeOperator(string value)
    {
        var normalized = value.Trim().ToUpperInvariant();
        var separator = normalized.LastIndexOf('\\');
        if (separator >= 0 && separator + 1 < normalized.Length)
        {
            normalized = normalized[(separator + 1)..];
        }
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 30)
        {
            throw new OracleServiceOrderValidationException("Usuário operador do Windows é inválido.");
        }
        return normalized;
    }

    private static DateTime ToBusinessDateTime(DateTimeOffset value)
        => TimeZoneInfo.ConvertTime(value, BusinessTimeZone).DateTime;

    private static string Truncate(string value, int maximumLength)
        => value.Length <= maximumLength ? value : value[..maximumLength];

    private static TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Local;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Local;
        }
    }
}
