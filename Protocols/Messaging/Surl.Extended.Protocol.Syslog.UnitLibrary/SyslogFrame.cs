namespace Surl.Extended.Protocol.Syslog;

/// <summary>What <see cref="SyslogFrameReader"/> found.</summary>
public enum SyslogFrameKind
{
    /// <summary>A whole message, as its framing delimits it, to be read by <see cref="SyslogMessageReader"/>.</summary>
    Message,

    /// <summary>Bytes no framing delimits a whole message in: malformed, with the reason.</summary>
    Malformed,

    /// <summary>A frame past the message limit: nothing is published and the connection is to be closed.</summary>
    TooLong,
}

/// <summary>One frame of a TCP or TLS syslog stream.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="Bytes">The message without its framing; empty for <see cref="SyslogFrameKind.TooLong"/>.</param>
/// <param name="MalformedReason">Why the frame is malformed; <see langword="null"/> unless it is.</param>
/// <param name="IsCutOff">
/// Whether the stream ended inside the frame: the sender's ending, unless Surl itself was closing.
/// </param>
public sealed record SyslogFrame(
    SyslogFrameKind Kind, ReadOnlyMemory<byte> Bytes, string? MalformedReason = null, bool IsCutOff = false);
