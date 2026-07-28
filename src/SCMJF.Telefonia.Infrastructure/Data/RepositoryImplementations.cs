using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Infrastructure.Data;

public sealed class DeviceRepository(
    IDbContextFactory<TelefoniaDbContext> factory,
    ITelephonyDataChangePublisher? dataChangePublisher = null) : IDeviceRepository
{
    public async Task<Device?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Devices.AsNoTracking().SingleOrDefaultAsync(value => value.Id == id, cancellationToken);
    }

    public async Task<Device?> GetByMacAddressAsync(string normalizedMacAddress, CancellationToken cancellationToken = default)
    {
        var mac = MacAddressNormalizer.Normalize(normalizedMacAddress);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Devices.AsNoTracking().SingleOrDefaultAsync(value => value.MacAddress == mac, cancellationToken);
    }

    public async Task<IReadOnlyList<Device>> ListEnabledAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Devices.AsNoTracking().Where(value => value.IsEnabled).OrderBy(value => value.Name).ToListAsync(cancellationToken);
    }

    public Task AddAsync(Device device, CancellationToken cancellationToken = default) => SaveAsync(device, false, cancellationToken);
    public Task UpdateAsync(Device device, CancellationToken cancellationToken = default) => SaveAsync(device, true, cancellationToken);

    public async Task UpdateTelemetryAsync(DeviceTelemetryUpdate update, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var device = await db.Devices.SingleOrDefaultAsync(
            value => value.Id == update.DeviceId,
            cancellationToken);
        if (device is null)
        {
            return;
        }

        device.LastSeenUtc = update.LastSeenUtc;
        if (!string.IsNullOrWhiteSpace(update.Model)) device.Model = update.Model;
        if (!string.IsNullOrWhiteSpace(update.Firmware)) device.Firmware = update.Firmware;
        if (!string.IsNullOrWhiteSpace(update.LocalExtension)) device.LocalExtension = update.LocalExtension;
        device.RegistrationStatus = update.RegistrationStatus;
        device.UpdatedAtUtc = update.UpdatedAtUtc;
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.Devices);
    }

    private async Task SaveAsync(Device device, bool update, CancellationToken cancellationToken)
    {
        device.MacAddress = MacAddressNormalizer.Normalize(device.MacAddress);
        device.IpAddress = IpAddressNormalizer.Normalize(device.IpAddress);
        device.AllowedSourceIp = IpAddressNormalizer.Normalize(
            string.IsNullOrWhiteSpace(device.AllowedSourceIp)
                ? device.IpAddress
                : device.AllowedSourceIp);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var sourceIp = device.AllowedSourceIp;
        var enabledSources = device.IsEnabled
            ? await db.Devices.AsNoTracking()
                .Where(value => value.IsEnabled && value.Id != device.Id)
                .Select(value => value.AllowedSourceIp ?? value.IpAddress)
                .ToListAsync(cancellationToken)
            : [];
        if (enabledSources.Any(existing => IpAddressNormalizer.AreEquivalent(existing, sourceIp)))
        {
            throw new InvalidOperationException($"O IP de origem {sourceIp} já pertence a outro telefone habilitado.");
        }

        if (update) db.Devices.Update(device); else await db.Devices.AddAsync(device, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.Devices);
    }
}

public sealed class RawEventRepository(
    IDbContextFactory<TelefoniaDbContext> factory,
    ITelephonyDataChangePublisher? dataChangePublisher = null) : IRawEventRepository
{
    public async Task AddAsync(RawEvent rawEvent, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.RawEvents.AddAsync(rawEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.RawEvents);
    }

    public async Task<RawEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.RawEvents.AsNoTracking().SingleOrDefaultAsync(value => value.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<RawEvent>> ListPendingAsync(int limit, CancellationToken cancellationToken = default)
    {
        var safeLimit = Math.Clamp(limit, 1, 10_000);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.RawEvents.AsNoTracking()
            .Where(value => value.ProcessingStatus == RawEventProcessingStatus.Pending)
            .OrderBy(value => value.ReceivedAtUtc)
            .Take(safeLimit)
            .ToListAsync(cancellationToken);
    }

    public async Task MarkProcessedAsync(Guid id, DateTimeOffset processedAtUtc, RawEventProcessingStatus status, string? error, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.RawEvents.SingleOrDefaultAsync(value => value.Id == id, cancellationToken);
        if (entity is null) return;
        entity.ProcessedAtUtc = processedAtUtc;
        entity.ProcessingStatus = status;
        entity.ProcessingError = error;
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.RawEvents);
    }
}

public sealed class CallRepository(
    IDbContextFactory<TelefoniaDbContext> factory,
    ITelephonyDataChangePublisher? dataChangePublisher = null) : ICallRepository
{
    public async Task<Call?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Calls.AsNoTracking().Include(value => value.HoldIntervals).SingleOrDefaultAsync(value => value.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Call>> FindByCorrelationAsync(Guid deviceId, string callId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var matching = await db.Calls.AsNoTracking().Include(value => value.HoldIntervals)
            .Where(value => value.DeviceId == deviceId && value.CallId == callId)
            .ToListAsync(cancellationToken);
        return matching.OrderByDescending(value => value.CorrelationOccurrence)
            .ThenByDescending(value => value.CreatedAtUtc)
            .ToList();
    }

    public Task AddAsync(Call call, CancellationToken cancellationToken = default) => SaveAsync(call, false, cancellationToken);
    public Task UpdateAsync(Call call, CancellationToken cancellationToken = default) => SaveAsync(call, true, cancellationToken);

    private async Task SaveAsync(Call call, bool update, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (!update)
        {
            await db.Calls.AddAsync(call, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            dataChangePublisher?.Publish(TelephonyDataArea.Calls);
            return;
        }

        var persisted = await db.Calls.Include(value => value.HoldIntervals)
            .SingleOrDefaultAsync(value => value.Id == call.Id, cancellationToken)
            ?? throw new InvalidOperationException("A ligação não existe mais no banco local.");
        db.Entry(persisted).CurrentValues.SetValues(call);
        foreach (var interval in call.HoldIntervals)
        {
            var persistedInterval = persisted.HoldIntervals.SingleOrDefault(value => value.Id == interval.Id);
            if (persistedInterval is null)
            {
                await db.HoldIntervals.AddAsync(interval, cancellationToken);
            }
            else
            {
                db.Entry(persistedInterval).CurrentValues.SetValues(interval);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.Calls);
    }
}

public sealed class ContactRepository(
    IDbContextFactory<TelefoniaDbContext> factory,
    ITelephonyDataChangePublisher? dataChangePublisher = null) : IContactRepository
{
    public async Task<Contact?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Contacts.AsNoTracking().SingleOrDefaultAsync(value => value.Id == id, cancellationToken);
    }

    public async Task<Contact?> GetActiveByExtensionAsync(string extension, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Contacts.AsNoTracking()
            .Where(value => value.IsActive && value.Extension == extension.Trim())
            .OrderByDescending(value => value.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Contact>> SearchAsync(string? search, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var query = db.Contacts.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(value => EF.Functions.Like(value.Extension, pattern) || EF.Functions.Like(value.Name, pattern) ||
                                         (value.Department != null && EF.Functions.Like(value.Department, pattern)) ||
                                         (value.Notes != null && EF.Functions.Like(value.Notes, pattern)));
        }
        return await query.OrderByDescending(value => value.IsActive).ThenBy(value => value.Name).ToListAsync(cancellationToken);
    }

    public Task AddAsync(Contact contact, CancellationToken cancellationToken = default) => SaveAsync(contact, false, cancellationToken);
    public Task UpdateAsync(Contact contact, CancellationToken cancellationToken = default) => SaveAsync(contact, true, cancellationToken);

    private async Task SaveAsync(Contact contact, bool update, CancellationToken cancellationToken)
    {
        contact.Extension = contact.Extension.Trim();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (contact.IsActive && await db.Contacts.AsNoTracking().AnyAsync(
                value => value.IsActive && value.Extension == contact.Extension && value.Id != contact.Id,
                cancellationToken))
        {
            throw new InvalidOperationException($"Já existe um contato ativo para o ramal {contact.Extension}.");
        }

        if (update) db.Contacts.Update(contact); else await db.Contacts.AddAsync(contact, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.Contacts);
    }
}

public sealed class CommandAuditRepository(
    IDbContextFactory<TelefoniaDbContext> factory,
    ITelephonyDataChangePublisher? dataChangePublisher = null) : ICommandAuditRepository
{
    public Task AddAsync(CommandAudit audit, CancellationToken cancellationToken = default) => SaveAsync(audit, false, cancellationToken);
    public Task UpdateAsync(CommandAudit audit, CancellationToken cancellationToken = default) => SaveAsync(audit, true, cancellationToken);

    private async Task SaveAsync(CommandAudit audit, bool update, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (update) db.CommandAudits.Update(audit); else await db.CommandAudits.AddAsync(audit, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        dataChangePublisher?.Publish(TelephonyDataArea.CommandAudits);
    }
}
