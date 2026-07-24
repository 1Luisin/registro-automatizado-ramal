using System.Net;

namespace SCMJF.Telefonia.Listener;

/// <summary>
/// Configures the HTTP receiver exposed to the Yealink devices.
/// </summary>
public sealed class TelephonyListenerOptions
{
    public const string SectionName = "Listener";

    /// <summary>
    /// Address used by the embedded Kestrel server. The default listens on all IPv4 interfaces.
    /// </summary>
    public string BindAddress { get; set; } = "0.0.0.0";

    public int Port { get; set; } = 8088;

    /// <summary>
    /// Keeps the compatibility endpoint restricted to known phone addresses.
    /// </summary>
    public bool EnforceSourceIpValidation { get; set; } = true;

    /// <summary>
    /// Exact IP addresses or CIDR blocks allowed to send events.
    /// </summary>
    public List<string> AllowedSourceIps { get; set; } = ["172.18.93.168"];

    public bool RequireToken { get; set; }

    /// <summary>
    /// Optional shared token. The value must be supplied by a protected configuration source.
    /// It is never included in event payloads, responses, or Listener logs.
    /// </summary>
    public string? Token { get; set; }

    internal static bool HasValidBindAddress(TelephonyListenerOptions options) =>
        IPAddress.TryParse(options.BindAddress, out _);

    internal static bool HasValidPort(TelephonyListenerOptions options) =>
        options.Port is > 0 and <= 65535;

    internal static bool HasUsableToken(TelephonyListenerOptions options) =>
        !options.RequireToken || !string.IsNullOrWhiteSpace(options.Token);

    internal static bool HasValidSourceRules(TelephonyListenerOptions options) =>
        !options.EnforceSourceIpValidation ||
        options.AllowedSourceIps.All(SourceIpRule.IsValid);
}
