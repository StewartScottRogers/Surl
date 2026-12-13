namespace Surl.Protocol.Abstractions;

/// <summary>
/// Where a <c>direct-tcpip</c> channel is in its life, as <see cref="SshForwardedChannelEvent"/> reports it.
/// </summary>
public enum SshForwardedChannelPhase
{
    /// <summary>The server confirmed the channel and its connection to the destination is open.</summary>
    Opened,

    /// <summary>The channel ended; the event carries the bytes each way and which side ended it.</summary>
    Closed,

    /// <summary>The server refused to open the channel; the event carries the reason code.</summary>
    Refused,
}
