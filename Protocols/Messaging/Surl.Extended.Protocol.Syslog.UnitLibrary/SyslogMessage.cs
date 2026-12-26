namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// One syslog message, read into its fields. A field the message does not carry, or carries as
/// RFC 5424's <c>-</c>, is <see langword="null"/>.
/// </summary>
public sealed record SyslogMessage
{
    private static readonly string[] FacilityNames =
    [
        "kern", "user", "mail", "daemon", "auth", "syslog", "lpr", "news", "uucp", "cron", "authpriv", "ftp",
        "12", "13", "14", "15",
        "local0", "local1", "local2", "local3", "local4", "local5", "local6", "local7",
    ];

    private static readonly string[] SeverityNames =
        ["emerg", "alert", "crit", "error", "warning", "notice", "info", "debug"];

    /// <summary>How the message was read.</summary>
    public required SyslogMessageFormat Format { get; init; }

    /// <summary>The whole message as received, without its framing.</summary>
    public required ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>The priority divided by 8; <see langword="null"/> when the message is malformed.</summary>
    public int? Facility { get; init; }

    /// <summary>The priority's remainder by 8; <see langword="null"/> when the message is malformed.</summary>
    public int? Severity { get; init; }

    /// <summary>The timestamp as the sender wrote it.</summary>
    public string? Timestamp { get; init; }

    /// <summary>The host name.</summary>
    public string? HostName { get; init; }

    /// <summary>RFC 5424's <c>APP-NAME</c>, or the BSD format's tag.</summary>
    public string? AppName { get; init; }

    /// <summary>RFC 5424's <c>PROCID</c>.</summary>
    public string? ProcessId { get; init; }

    /// <summary>RFC 5424's <c>MSGID</c>.</summary>
    public string? MessageId { get; init; }

    /// <summary>RFC 5424's structured data as the sender wrote it, escapes included.</summary>
    public string? StructuredData { get; init; }

    /// <summary>The free-form message's bytes, a byte order mark included.</summary>
    public ReadOnlyMemory<byte>? Text { get; init; }

    /// <summary>Why the message is malformed; <see langword="null"/> when it is not.</summary>
    public string? MalformedReason { get; init; }

    /// <summary>
    /// The message bus topic (ADR-0232 decision 7): <c>syslog/&lt;facility&gt;/&lt;severity&gt;</c>, or
    /// <c>syslog/malformed</c>. Facilities 12 to 15, which the specification does not name, are their numbers.
    /// </summary>
    public string Topic => Facility is { } facility && Severity is { } severity
        ? $"syslog/{FacilityNames[facility]}/{SeverityNames[severity]}"
        : "syslog/malformed";

    /// <summary>A message that cannot be read.</summary>
    /// <param name="bytes">The bytes received, which are kept.</param>
    /// <param name="reason">Why they cannot be read.</param>
    /// <returns>The malformed message.</returns>
    public static SyslogMessage Malformed(ReadOnlyMemory<byte> bytes, string reason) =>
        new() { Format = SyslogMessageFormat.Malformed, Bytes = bytes, MalformedReason = reason };
}
