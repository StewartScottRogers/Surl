using System.Net;

namespace Surl.TunnelIp;

/// <summary>Where the endpoint hands the packets it writes: the WireGuard peer encrypts them, a test records them (ADR-0219 decision 4).</summary>
public interface ITunnelPacketSink
{
    /// <summary>Takes one packet to send.</summary>
    /// <param name="destination">The packet's destination address, which routing by allowed IPs keys on.</param>
    /// <param name="packet">The whole IPv4 or IPv6 packet.</param>
    void Send(IPAddress destination, ReadOnlyMemory<byte> packet);
}
