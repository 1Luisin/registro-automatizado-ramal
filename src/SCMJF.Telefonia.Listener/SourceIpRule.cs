using System.Net;
using System.Net.Sockets;

namespace SCMJF.Telefonia.Listener;

internal static class SourceIpRule
{
    public static bool IsValid(string rule) => TryParse(rule, out _, out _);

    public static bool Matches(IPAddress address, string rule)
    {
        if (!TryParse(rule, out var network, out var prefixLength))
        {
            return false;
        }

        var candidate = Normalize(address);
        network = Normalize(network!);

        if (candidate.AddressFamily != network.AddressFamily)
        {
            return false;
        }

        var candidateBytes = candidate.GetAddressBytes();
        var networkBytes = network.GetAddressBytes();
        var fullBytes = prefixLength / 8;
        var remainingBits = prefixLength % 8;

        for (var index = 0; index < fullBytes; index++)
        {
            if (candidateBytes[index] != networkBytes[index])
            {
                return false;
            }
        }

        if (remainingBits == 0)
        {
            return true;
        }

        var mask = (byte)(0xFF << (8 - remainingBits));
        return (candidateBytes[fullBytes] & mask) == (networkBytes[fullBytes] & mask);
    }

    private static bool TryParse(string? rule, out IPAddress? network, out int prefixLength)
    {
        network = null;
        prefixLength = 0;

        if (string.IsNullOrWhiteSpace(rule))
        {
            return false;
        }

        var parts = rule.Trim().Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2 || !IPAddress.TryParse(parts[0], out network))
        {
            return false;
        }

        network = Normalize(network);
        var maximumPrefixLength = network.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;

        if (parts.Length == 1)
        {
            prefixLength = maximumPrefixLength;
            return true;
        }

        return int.TryParse(parts[1], out prefixLength) &&
               prefixLength >= 0 &&
               prefixLength <= maximumPrefixLength;
    }

    internal static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
