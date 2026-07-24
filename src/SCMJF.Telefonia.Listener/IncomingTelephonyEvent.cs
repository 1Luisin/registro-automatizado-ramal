using System.Collections.ObjectModel;

namespace SCMJF.Telefonia.Listener;

/// <summary>
/// Sanitized boundary model persisted before an event is queued for consolidation.
/// </summary>
public sealed record IncomingTelephonyEvent
{
    public required Guid Id { get; init; }

    public required DateTimeOffset ReceivedAtUtc { get; init; }

    public required string RemoteIp { get; init; }

    /// <summary>
    /// Raw event name as sent by the phone. Unknown values are retained here.
    /// </summary>
    public required string RawEventName { get; init; }

    /// <summary>
    /// A known upper-case event name, or UNKNOWN when the phone sends a future event.
    /// </summary>
    public required string EventName { get; init; }

    public required bool IsKnownEvent { get; init; }

    public string? MacAddress { get; init; }

    public string? PhoneIp { get; init; }

    public string? Model { get; init; }

    public string? Firmware { get; init; }

    public string? LocalExtension { get; init; }

    public string? LocalUri { get; init; }

    public string? RemoteUri { get; init; }

    public string? RemoteDisplayName { get; init; }

    /// <summary>
    /// The Yealink call identifier is intentionally represented as text.
    /// </summary>
    public string? CallId { get; init; }

    public string? CallerId { get; init; }

    public string? CalledNumber { get; init; }

    /// <summary>
    /// Original query reconstructed with sensitive values redacted.
    /// </summary>
    public required string QueryString { get; init; }

    /// <summary>
    /// Every received parameter. Sensitive values are replaced by [REDACTED].
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Parameters { get; init; }

    /// <summary>
    /// Parameters not currently understood by this version, preserved for future compatibility.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> AdditionalParameters { get; init; }

    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> AsReadOnly(
        IDictionary<string, IReadOnlyList<string>> values) =>
        new ReadOnlyDictionary<string, IReadOnlyList<string>>(values);
}

public static class TelephonyEventNames
{
    public const string Unknown = "UNKNOWN";

    private static readonly HashSet<string> KnownNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "INCOMING",
        "OUTGOING",
        "ESTABLISHED",
        "TERMINATED",
        "MISSED",
        "REJECTED",
        "CANCEL_OUT",
        "REMOTE_BUSY",
        "REMOTE_CANCELED",
        "HOLD",
        "UNHOLD",
        "TRANSFER",
        "BLIND_TRANSFER",
        "ATTENDED_TRANSFER",
        "TRANSFER_FAILED",
        "TRANSFER_FINISHED",
        "FORWARD_INCOMING",
        "ANSWER_NEW_INCOMING",
        "PHONE_STARTED",
        "REGISTERED",
        "UNREGISTERED",
        "REGISTER_FAILED",
        "IP_CHANGED",
        "AUTOP_FINISHED"
    };

    public static bool IsKnown(string name) => KnownNames.Contains(name);

    public static string Normalize(string name) =>
        IsKnown(name) ? name.Trim().ToUpperInvariant() : Unknown;
}
