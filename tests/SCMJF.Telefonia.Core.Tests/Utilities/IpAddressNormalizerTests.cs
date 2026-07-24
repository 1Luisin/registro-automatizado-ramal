using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Tests.Utilities;

public sealed class IpAddressNormalizerTests
{
    [Theory]
    [InlineData("172.18.93.168", "172.18.93.168")]
    [InlineData("::ffff:172.18.93.168", "172.18.93.168")]
    [InlineData("2001:0db8:0:0:0:0:0:1", "2001:db8::1")]
    public void NormalizeReturnsCanonicalAddress(string value, string expected)
    {
        Assert.Equal(expected, IpAddressNormalizer.Normalize(value));
    }

    [Fact]
    public void AreEquivalentRecognizesMappedIpv4AndRejectsInvalidInput()
    {
        Assert.True(IpAddressNormalizer.AreEquivalent("::ffff:172.18.93.168", "172.18.93.168"));
        Assert.False(IpAddressNormalizer.AreEquivalent("não-é-ip", "172.18.93.168"));
    }
}
