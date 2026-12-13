namespace Surl.Protocol.Abstractions;

/// <summary>
/// Which side ended a <c>direct-tcpip</c> channel.
/// </summary>
public enum SshForwardedChannelEnd
{
    /// <summary>The SSH client closed the channel, or the SSH connection ended.</summary>
    Client,

    /// <summary>The destination closed its connection or it failed.</summary>
    Origin,
}
