using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Services;

namespace SCMJF.Telefonia.Core.Tests.Services;

public sealed class YealinkActionUrlGeneratorTests
{
    [Fact]
    public void GenerateAll_CoversEveryRequiredEvent()
    {
        var generator = new YealinkActionUrlGenerator("172.18.2.6", 8088);

        var urls = generator.GenerateAll();

        Assert.Equal(24, urls.Count);
        Assert.Contains(TelephonyEventType.Incoming, urls.Keys);
        Assert.Contains(TelephonyEventType.AutopFinished, urls.Keys);
        Assert.DoesNotContain(TelephonyEventType.Unknown, urls.Keys);
    }

    [Fact]
    public void Generate_IncomingContainsFullYealinkMacros()
    {
        var generator = new YealinkActionUrlGenerator("172.18.2.6", 8088);

        var url = generator.Generate(TelephonyEventType.Incoming);

        Assert.StartsWith("http://172.18.2.6:8088/api/telefonia/evento?evento=INCOMING", url, StringComparison.Ordinal);
        Assert.Contains("&mac=$mac", url, StringComparison.Ordinal);
        Assert.Contains("&ip_tel=$ip", url, StringComparison.Ordinal);
        Assert.Contains("&modelo=$model", url, StringComparison.Ordinal);
        Assert.Contains("&firmware=$firmware", url, StringComparison.Ordinal);
        Assert.Contains("&ramal_local=$active_user", url, StringComparison.Ordinal);
        Assert.Contains("&local=$local", url, StringComparison.Ordinal);
        Assert.Contains("&remote=$remote", url, StringComparison.Ordinal);
        Assert.Contains("&nome_remoto=$display_remote", url, StringComparison.Ordinal);
        Assert.Contains("&call_id=$call_id", url, StringComparison.Ordinal);
        Assert.Contains("&caller_id=$callerID", url, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_OutgoingContainsCalledNumberMacro()
    {
        var generator = new YealinkActionUrlGenerator("http://172.18.2.6:8088/api/telefonia/evento");

        var url = generator.Generate(TelephonyEventType.Outgoing);

        Assert.Contains("evento=OUTGOING", url, StringComparison.Ordinal);
        Assert.Contains("numero_chamado=$calledNumber", url, StringComparison.Ordinal);
        Assert.DoesNotContain("ip_tel=", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_DeviceEventUsesDeviceMacrosAndNoCallId()
    {
        var generator = new YealinkActionUrlGenerator("172.18.2.6", 8088);

        var url = generator.Generate(TelephonyEventType.Registered);

        Assert.Contains("evento=REGISTERED", url, StringComparison.Ordinal);
        Assert.Contains("ip_tel=$ip", url, StringComparison.Ordinal);
        Assert.Contains("modelo=$model", url, StringComparison.Ordinal);
        Assert.DoesNotContain("call_id=", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_OptionallyAppendsEncodedToken()
    {
        var generator = new YealinkActionUrlGenerator(
            "http://172.18.2.6:8088/api/telefonia/evento?origem=yealink",
            "segredo com + e ç");

        var url = generator.Generate(TelephonyEventType.Hold, includeToken: true);

        Assert.Contains("?origem=yealink&evento=HOLD", url, StringComparison.Ordinal);
        Assert.EndsWith("&token=segredo%20com%20%2B%20e%20%C3%A7", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_WithTokenRequestedButNotConfiguredFailsClearly()
    {
        var generator = new YealinkActionUrlGenerator("172.18.2.6", 8088);

        Assert.Throws<InvalidOperationException>(() =>
            generator.Generate(TelephonyEventType.Hold, includeToken: true));
    }

    [Theory]
    [InlineData("ftp://172.18.2.6/file")]
    [InlineData("not-a-url")]
    public void Constructor_RejectsUnsafeOrRelativeBaseUrl(string value)
    {
        Assert.Throws<ArgumentException>(() => new YealinkActionUrlGenerator(value));
    }
}
