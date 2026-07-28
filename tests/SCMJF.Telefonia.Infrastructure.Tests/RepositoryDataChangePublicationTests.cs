using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class RepositoryDataChangePublicationTests
{
    [Fact]
    public async Task SuccessfulWritesPublishTheAreaOwnedByEachRepository()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var publisher = new RecordingDataChangePublisher();
        var now = new DateTimeOffset(2026, 7, 28, 18, 30, 0, TimeSpan.Zero);

        var deviceRepository = new DeviceRepository(factory, publisher);
        var device = TestDevices.Create("805E0C22913E", "172.18.93.168");
        await deviceRepository.AddAsync(device, cancellationToken);
        device.Name = "Yealink atualizado";
        device.UpdatedAtUtc = now;
        await deviceRepository.UpdateAsync(device, cancellationToken);
        await deviceRepository.UpdateTelemetryAsync(
            new DeviceTelemetryUpdate(
                device.Id,
                now,
                "SIP-T31P",
                "124.86.0.40",
                "2199",
                DeviceRegistrationStatus.Registered,
                now),
            cancellationToken);

        var rawEventRepository = new RawEventRepository(factory, publisher);
        var rawEvent = new RawEvent
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            EventType = TelephonyEventType.Incoming,
            RawEventName = "INCOMING",
            CallId = "data-change-raw-event",
            QueryString = "event=INCOMING",
            ParametersJson = "{}",
            ReceivedAtUtc = now
        };
        await rawEventRepository.AddAsync(rawEvent, cancellationToken);
        await rawEventRepository.MarkProcessedAsync(
            rawEvent.Id,
            now.AddSeconds(1),
            RawEventProcessingStatus.Processed,
            null,
            cancellationToken);

        var callRepository = new CallRepository(factory, publisher);
        var call = new Call
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            CallId = "data-change-call",
            Direction = CallDirection.Incoming,
            Status = CallStatus.Ringing,
            StartedAtUtc = now,
            LastEventAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        await callRepository.AddAsync(call, cancellationToken);
        call.Status = CallStatus.InProgress;
        call.EstablishedAtUtc = now.AddSeconds(2);
        call.LastEventAtUtc = now.AddSeconds(2);
        call.UpdatedAtUtc = now.AddSeconds(2);
        await callRepository.UpdateAsync(call, cancellationToken);

        var contactRepository = new ContactRepository(factory, publisher);
        var contact = new Contact
        {
            Id = Guid.NewGuid(),
            Extension = "2199",
            Name = "Secretaria",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        await contactRepository.AddAsync(contact, cancellationToken);
        contact.Department = "Administracao";
        contact.UpdatedAtUtc = now.AddMinutes(1);
        await contactRepository.UpdateAsync(contact, cancellationToken);

        var commandAuditRepository = new CommandAuditRepository(factory, publisher);
        var audit = new CommandAudit
        {
            Id = Guid.NewGuid(),
            DeviceId = device.Id,
            CallId = call.Id,
            CommandType = YealinkCommandType.Answer,
            CommandValue = "ANSWER",
            RequestedAtUtc = now
        };
        await commandAuditRepository.AddAsync(audit, cancellationToken);
        audit.CompletedAtUtc = now.AddMilliseconds(250);
        audit.HttpStatusCode = 200;
        audit.Result = "OK";
        await commandAuditRepository.UpdateAsync(audit, cancellationToken);

        Assert.Equal(
            [
                TelephonyDataArea.Devices,
                TelephonyDataArea.Devices,
                TelephonyDataArea.Devices,
                TelephonyDataArea.RawEvents,
                TelephonyDataArea.RawEvents,
                TelephonyDataArea.Calls,
                TelephonyDataArea.Calls,
                TelephonyDataArea.Contacts,
                TelephonyDataArea.Contacts,
                TelephonyDataArea.CommandAudits,
                TelephonyDataArea.CommandAudits
            ],
            publisher.PublishedAreas);
    }

    [Fact]
    public async Task MissingTargetsDoNotPublishTelemetryOrProcessingChanges()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var publisher = new RecordingDataChangePublisher();
        var now = DateTimeOffset.UtcNow;

        await new DeviceRepository(factory, publisher).UpdateTelemetryAsync(
            new DeviceTelemetryUpdate(
                Guid.NewGuid(),
                now,
                null,
                null,
                null,
                DeviceRegistrationStatus.Unknown,
                now),
            cancellationToken);
        await new RawEventRepository(factory, publisher).MarkProcessedAsync(
            Guid.NewGuid(),
            now,
            RawEventProcessingStatus.Processed,
            null,
            cancellationToken);

        Assert.Empty(publisher.PublishedAreas);
    }

    [Fact]
    public async Task FailedSaveDoesNotPublishAChange()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var publisher = new RecordingDataChangePublisher();
        var now = DateTimeOffset.UtcNow;
        var call = new Call
        {
            Id = Guid.NewGuid(),
            DeviceId = Guid.NewGuid(),
            CallId = "missing-device",
            Direction = CallDirection.Incoming,
            Status = CallStatus.Ringing,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await Assert.ThrowsAsync<DbUpdateException>(
            () => new CallRepository(factory, publisher).AddAsync(call, cancellationToken));

        Assert.Empty(publisher.PublishedAreas);
    }
}

internal sealed class RecordingDataChangePublisher : ITelephonyDataChangePublisher
{
    private readonly List<TelephonyDataArea> _publishedAreas = [];

    public IReadOnlyList<TelephonyDataArea> PublishedAreas => _publishedAreas;

    public void Publish(TelephonyDataArea areas) => _publishedAreas.Add(areas);
}
