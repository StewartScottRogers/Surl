namespace Surl.Extended.Protocol.WireGuard;

/// <summary>Where the packets the peer opens go: the user-space IP endpoint of ADR-0219 decision 4.</summary>
public interface IWireGuardPacketSink
{
    /// <summary>Takes one IP packet that opened from a client's transport data, with the padding already taken off.</summary>
    /// <param name="peerPublicKey">The client's static public key, which names who sent it.</param>
    /// <param name="packet">The packet; never empty (a keepalive is not handed on).</param>
    /// <param name="cancellationToken">Cuts the work off when the exchange ends.</param>
    ValueTask ReceivePacketAsync(byte[] peerPublicKey, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken);
}
