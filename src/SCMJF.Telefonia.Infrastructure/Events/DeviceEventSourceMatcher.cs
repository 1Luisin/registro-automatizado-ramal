using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Utilities;

namespace SCMJF.Telefonia.Infrastructure.Events;

internal static class DeviceEventSourceMatcher
{
    public static Device? Resolve(
        IEnumerable<Device> enabledDevices,
        string? remoteIp,
        string? claimedMacAddress)
    {
        var sourceMatches = enabledDevices
            .Where(device => MatchesSource(device, remoteIp))
            .ToList();

        if (TryNormalizeMacAddress(claimedMacAddress, out var normalizedMacAddress))
        {
            return sourceMatches.FirstOrDefault(device =>
                string.Equals(device.MacAddress, normalizedMacAddress, StringComparison.OrdinalIgnoreCase));
        }

        return sourceMatches.Count == 1 ? sourceMatches[0] : null;
    }

    public static bool MatchesTrustedIdentity(
        Device device,
        string? remoteIp,
        string? claimedMacAddress)
    {
        if (!device.IsEnabled || !MatchesSource(device, remoteIp))
        {
            return false;
        }

        return !TryNormalizeMacAddress(claimedMacAddress, out var normalizedMacAddress) ||
               string.Equals(device.MacAddress, normalizedMacAddress, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesSource(Device device, string? remoteIp)
    {
        var expectedIp = string.IsNullOrWhiteSpace(device.AllowedSourceIp)
            ? device.IpAddress
            : device.AllowedSourceIp;
        return IpAddressNormalizer.AreEquivalent(expectedIp, remoteIp);
    }

    private static bool TryNormalizeMacAddress(string? value, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            normalized = MacAddressNormalizer.Normalize(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
