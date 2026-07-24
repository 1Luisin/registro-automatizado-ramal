using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;
using SCMJF.Telefonia.Core.Parsing;
using SCMJF.Telefonia.Core.Services;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class CallConsolidatorTests
{
    private readonly TelephonyEventParser _parser = new();
    private readonly CallConsolidator _consolidator = new();
    private static readonly Guid DeviceId = Guid.Parse("54049c5f-a5f9-4e66-82d9-85434241b8da");
    private static readonly Guid RecordId = Guid.Parse("8c381f5e-c495-470b-be7f-f1ac134c5f06");

    [Fact]
    public void Consolidate_RealRequiredScenarioProducesSixNineAndFifteenSeconds()
    {
        var incoming = Parse("INCOMING", LocalTime(14), includeAllFields: true);
        var established = Parse("ESTABLISHED", LocalTime(20), includeAllFields: false);
        var terminated = Parse("TERMINATED", LocalTime(29), includeAllFields: false);

        var call = Consolidate(incoming, established, terminated);

        Assert.Equal(RecordId, call.Id);
        Assert.Equal("45452", call.CallId);
        Assert.Equal(CallDirection.Incoming, call.Direction);
        Assert.Equal("STJF-2199", call.LocalExtension);
        Assert.Equal("2197", call.RemoteExtension);
        Assert.Equal("Arthur", call.DisplayedRemoteName);
        Assert.Equal(6, call.RingDurationSeconds);
        Assert.Equal(9, call.ConnectedDurationSeconds);
        Assert.Equal(0, call.HoldDurationSeconds);
        Assert.Equal(9, call.TalkDurationSeconds);
        Assert.Equal(15, call.TotalDurationSeconds);
        Assert.Equal(CallStatus.Finished, call.Status);
    }

    [Fact]
    public void Consolidate_SortsEventsReceivedFromStorageOutOfOrder()
    {
        var incoming = Parse("INCOMING", LocalTime(14), includeAllFields: true);
        var established = Parse("ESTABLISHED", LocalTime(20), includeAllFields: false);
        var terminated = Parse("TERMINATED", LocalTime(29), includeAllFields: false);

        var call = Consolidate(terminated, incoming, established);

        Assert.Equal(CallDirection.Incoming, call.Direction);
        Assert.Equal(CallStatus.Finished, call.Status);
        Assert.Equal(6, call.RingDurationSeconds);
        Assert.Equal(9, call.TalkDurationSeconds);
        Assert.Equal(15, call.TotalDurationSeconds);
    }

    [Fact]
    public void Consolidate_DoesNotMutateBaseline()
    {
        var baseline = Consolidate(Parse("INCOMING", LocalTime(14), includeAllFields: true));
        var originalStatus = baseline.Status;
        var request = Request(new[] { Parse("MISSED", LocalTime(20), includeAllFields: false) }) with
        {
            Baseline = baseline
        };

        var result = _consolidator.Consolidate(request);

        Assert.Equal(originalStatus, baseline.Status);
        Assert.Null(baseline.TerminatedAtUtc);
        Assert.NotSame(baseline, result);
        Assert.Equal(CallStatus.Missed, result.Status);
    }

    [Fact]
    public void Consolidate_IgnoresDeviceAndMismatchedCallEvents()
    {
        var incoming = Parse("INCOMING", LocalTime(14), includeAllFields: true);
        var device = Parse("REGISTERED", LocalTime(15), includeAllFields: false);
        var other = _parser.Parse(new Dictionary<string, string?>
        {
            ["evento"] = "TERMINATED",
            ["call_id"] = "another-call"
        }, LocalTime(29));

        var call = Consolidate(incoming, device, other);

        Assert.Equal(CallStatus.Ringing, call.Status);
        Assert.Null(call.TerminatedAtUtc);
    }

    private SCMJF.Telefonia.Core.Entities.Call Consolidate(params ParsedTelephonyEvent[] events) =>
        _consolidator.Consolidate(Request(events));

    private static CallConsolidationRequest Request(IReadOnlyCollection<ParsedTelephonyEvent> events) => new(
        RecordId,
        DeviceId,
        "45452",
        1,
        events,
        LocalTime(14));

    private ParsedTelephonyEvent Parse(string eventName, DateTimeOffset at, bool includeAllFields)
    {
        var values = new Dictionary<string, string?>
        {
            ["evento"] = eventName,
            ["mac"] = "805E0C22913E",
            ["ramal_local"] = "STJF-2199",
            ["local"] = "sip:STJF-2199@172.18.80.1",
            ["remote"] = "sip:2197@172.18.80.1",
            ["nome_remoto"] = "Arthur",
            ["call_id"] = "45452"
        };

        if (includeAllFields)
        {
            values["ip_tel"] = "172.18.93.168";
            values["modelo"] = "SIP-T23G";
            values["firmware"] = "44.84.200.8";
            values["caller_id"] = "Arthur";
        }

        return _parser.Parse(values, at);
    }

    private static DateTimeOffset LocalTime(int seconds) =>
        new DateTimeOffset(2026, 7, 24, 14, 21, 0, TimeSpan.FromHours(-3)).AddSeconds(seconds);
}
