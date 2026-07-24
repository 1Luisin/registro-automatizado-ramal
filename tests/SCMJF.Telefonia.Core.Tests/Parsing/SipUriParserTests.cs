using SCMJF.Telefonia.Core.Parsing;

namespace SCMJF.Telefonia.Core.Tests.Parsing;

public sealed class SipUriParserTests
{
    [Fact]
    public void Parse_ExtractsNumericExtensionAndHost()
    {
        var result = SipUriParser.Parse("sip:2197@172.18.80.1");

        Assert.NotNull(result);
        Assert.Equal("sip", result.Scheme);
        Assert.Equal("2197", result.User);
        Assert.Equal("172.18.80.1", result.Host);
    }

    [Fact]
    public void Parse_ExtractsAlphaNumericLocalExtension()
    {
        var result = SipUriParser.Parse("sip:STJF-2199@172.18.80.1");

        Assert.NotNull(result);
        Assert.Equal("STJF-2199", result.User);
    }

    [Fact]
    public void Parse_SupportsSipsDisplayNameEncodedValuesPortParametersAndHeaders()
    {
        var result = SipUriParser.Parse(
            "\"João da Silva\" <sips:STJF%2D2199@pbx.intra:5061;transport=tls?subject=Jo%C3%A3o>");

        Assert.NotNull(result);
        Assert.Equal("sips", result.Scheme);
        Assert.Equal("STJF-2199", result.User);
        Assert.Equal("pbx.intra", result.Host);
        Assert.Equal(5061, result.Port);
        Assert.Equal("tls", result.Parameters["transport"]);
        Assert.Equal("João", result.Headers["subject"]);
    }

    [Theory]
    [InlineData("+553232220000", "+553232220000")]
    [InlineData("  0800 123 456  ", "0800 123 456")]
    [InlineData("sip:2197@pbx;user=phone", "2197")]
    public void ExtractUser_SupportsExternalAndParameterizedNumbers(string value, string expected)
    {
        Assert.Equal(expected, SipUriParser.ExtractUser(value));
    }

    [Fact]
    public void Parse_ReturnsNullForMissingValue()
    {
        Assert.Null(SipUriParser.Parse(null));
        Assert.Null(SipUriParser.Parse("  "));
    }
}
