using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Core.Tests.Utilities;

public sealed class MacAddressNormalizerTests
{
    [Theory]
    [InlineData("80:5e:0c:22:91:3e")]
    [InlineData("80-5E-0C-22-91-3E")]
    [InlineData("805e.0c22.913e")]
    public void Normalize_ReturnsCanonicalValue(string value)
    {
        Assert.Equal("805E0C22913E", MacAddressNormalizer.Normalize(value));
    }

    [Fact]
    public void Normalize_RejectsInvalidValue()
    {
        Assert.Throws<FormatException>(() => MacAddressNormalizer.Normalize("805E"));
        Assert.Throws<FormatException>(() => MacAddressNormalizer.Normalize("80ZZ5E0C22913E"));
    }
}
