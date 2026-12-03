using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Parsing;

namespace SCMJF.Telefonia.Core.Tests.Parsing;

public sealed class TelephonyEventParserTests
{
    private readonly TelephonyEventParser _parser = new();
    private static readonly DateTimeOffset Now = new(2026, 7, 24, 17, 21, 14, TimeSpan.Zero);

    [Fact]
    public void ParseQueryString_ExtractsRealFieldsAndDecodesAccents()
    {
        const string query = "?evento=INCOMING&mac=80%3A5e%3A0c%3A22%3A91%3A3e&ramal_local=STJF-2199" +
                             "&local=sip%3ASTJF-2199%40172.18.80.1&remote=sip%3A2197%40172.18.80.1" +
                             "&nome_remoto=Jo%C3%A3o+da+Silva&call_id=00045452&futuro=sim";

        var result = _parser.ParseQueryString(query, Now, "172.18.93.168");

        Assert.Equal(TelephonyEventType.Incoming, result.EventType);
        Assert.Equal("805E0C22913E", result.MacAddress);
        Assert.Equal("STJF-2199", result.LocalExtension);
        Assert.Equal("2197", result.RemoteExtension);
        Assert.Equal("João da Silva", result.DisplayedRemoteName);
        Assert.Equal("00045452", result.CallId);
        Assert.Equal("172.18.93.168", result.EffectivePhoneIp);
        Assert.Equal("sim", result.UnknownParameters["futuro"]);
    }

    [Fact]
    public void Parse_PrefersRemoteUriAsRemoteIdentity()
    {
        var result = _parser.Parse(new Dictionary<string, string?>
        {
            ["evento"] = "OUTGOING",
            ["remote"] = "sip:2197@pbx",
            ["numero_chamado"] = "9999",
            ["caller_id"] = "Nome não confiável"
        }, Now);

        Assert.Equal("2197", result.RemoteExtension);
        Assert.Equal("Nome não confiável", result.CallerId);
    }

    [Fact]
    public void Parse_UsesCalledNumberOnlyWhenRemoteIsMissing()
    {
        var result = _parser.Parse(new Dictionary<string, string?>
        {
            ["evento"] = "OUTGOING",
            ["numero_chamado"] = "+553232220000"
        }, Now);

        Assert.Equal("+553232220000", result.RemoteExtension);
        Assert.Null(result.LocalExtension);
    }

    [Theory]
    [InlineData("remote-canceled", TelephonyEventType.RemoteCanceled)]
    [InlineData(" blind transfer ", TelephonyEventType.BlindTransfer)]
    [InlineData("UN_HOLD", TelephonyEventType.Unhold)]
    [InlineData("evento-novo-firmware", TelephonyEventType.Unknown)]
    [InlineData(null, TelephonyEventType.Unknown)]
    public void ParseEventType_IsTolerantAndUnknownSafe(string? value, TelephonyEventType expected)
    {
        Assert.Equal(expected, TelephonyEventParser.ParseEventType(value));
    }

    [Fact]
    public void Parse_UnknownEventIsPreservedWithoutThrowing()
    {
        var result = _parser.Parse(new Dictionary<string, string?>
        {
            ["evento"] = "NEW_MAGIC_EVENT",
            ["call_id"] = "abc-123"
        }, Now);

        Assert.Equal(TelephonyEventType.Unknown, result.EventType);
        Assert.Equal("NEW_MAGIC_EVENT", result.RawEventName);
        Assert.Equal("abc-123", result.CallId);
        Assert.False(result.IsCallEvent);
    }

    [Fact]
    public void Parse_PhoneIpFallsBackToRequestSource()
    {
        var result = _parser.Parse(
            new Dictionary<string, string?> { ["evento"] = "REGISTERED" },
            Now,
            "172.18.93.168");

        Assert.Equal("172.18.93.168", result.EffectivePhoneIp);
        Assert.True(result.IsDeviceEvent);
    }

    [Theory]
    [InlineData("UNHOLD", "41996c", "41996")]
    [InlineData("UN_HOLD", "41996C", "41996")]
    [InlineData("UNHOLD", "abc", "abc")]
    [InlineData("HOLD", "41996c", "41996c")]
    public void Parse_NormalizesT23GUnholdCallIdSuffix(
        string eventName,
        string callId,
        string expected)
    {
        var result = _parser.Parse(new Dictionary<string, string?>
        {
            ["evento"] = eventName,
            ["call_id"] = callId
        }, Now);

        Assert.Equal(expected, result.CallId);
    }
}
