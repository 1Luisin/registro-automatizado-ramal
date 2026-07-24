using System.Net;

namespace SCMJF.Telefonia.Core.Utilities;

public static class IpAddressNormalizer
{
    public static string Normalize(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!IPAddress.TryParse(value.Trim(), out var address))
        {
            throw new FormatException("O endereço IP é inválido.");
        }

        return Normalize(address).ToString();
    }

    public static bool AreEquivalent(string? left, string? right)
    {
        if (!IPAddress.TryParse(left, out var leftAddress) ||
            !IPAddress.TryParse(right, out var rightAddress))
        {
            return false;
        }

        return Normalize(leftAddress).Equals(Normalize(rightAddress));
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
