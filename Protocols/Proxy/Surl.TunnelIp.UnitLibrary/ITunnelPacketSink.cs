using System.Net;

namespace Surl.TunnelIp;

/// <summary>Where the endpoint hands the packets it writes: the WireGuard peer encrypts them, a test records them (ADR-0219 decision 4).</summary>
public interface ITunnelPacketSink
{
    /// <summary>Takes one packet to send. The WireGuard sink sends it to (1) the listed client whose address is the destination, else (2) the client learned from the source address of an accepted unlisted peer's packets, else (3) the first listed client with no address; a packet nobody may receive is dropped.</summary>
    /// <param name="destination">The packet's destination address, which routing keys on.</param>
    /// <param name="packet">The whole IPv4 or IPv6 packet.</param>
    void Send(IPAddress destination, ReadOnlyMemory<byte> packet);
}
