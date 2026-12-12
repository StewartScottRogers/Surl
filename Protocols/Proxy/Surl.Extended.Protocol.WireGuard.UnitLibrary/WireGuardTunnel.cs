using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The WireGuard peer and the user-space IP endpoint joined (ADR-0219 decisions 4 and 5): the packets the peer opens go to the endpoint,
/// after cryptokey routing has checked that each came from an address its client may use (whitepaper section 2), and the packets the
/// endpoint writes go back through the session of the client whose allowed address holds the destination. It exposes the
/// <see cref="WireGuardProtocolServer"/> to register as the <c>wireguard</c> datagram server and the <see cref="TunnelListenerFactory"/>
/// the composition starts the servers inside the tunnel with. Disposing it resets every tunnel connection and ends every session.
/// </summary>
public sealed class WireGuardTunnel : IWireGuardPacketSink, ITunnelPacketSink, IAsyncDisposable
{
    private const int Ipv4SourceAddressOffset = 12;
    private const int Ipv4AddressLength = 4;
    private const int Ipv6SourceAddressOffset = 8;
    private const int Ipv6AddressLength = 16;

    private readonly TunnelEndpoint endpoint;
    private readonly List<WireGuardPeer> peers;
    private readonly CancellationTokenSource stopped = new();
    private int disposed;

    /// <summary>Prepares a peer whose clients are served by an endpoint at <paramref name="tunnelAddress"/>.</summary>
    /// <param name="privateKey">The peer's static private key, 32 bytes.</param>
    /// <param name="allowedPeers">The clients that may handshake, each with the inner address it may use.</param>
    /// <param name="random">Where ephemeral keys, session indexes and cookie secrets come from.</param>
    /// <param name="tunnelAddress">The peer's own address inside the tunnel, which the servers inside it listen on.</param>
    /// <param name="timeProvider">The clock of the TCP timers.</param>
    /// <param name="identifiers">Where the TCP initial sequence numbers come from.</param>
    /// <param name="mtu">The tunnel MTU, 576 to 1500; it fixes the MSS the endpoint offers.</param>
    /// <param name="tlsUpgrader">Runs the server TLS handshake for a connection whose server upgrades to TLS (<c>https</c>, <c>ftps</c>, <c>imaps</c> listen URLs inside the tunnel, ADR-0219 decision 5); null serves no TLS and such an upgrade throws <see cref="NotSupportedException"/>.</param>
    /// <exception cref="ArgumentException">A key is not 32 bytes, a client is listed twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The MTU is out of range.</exception>
    public WireGuardTunnel(
        byte[] privateKey,
        IEnumerable<WireGuardPeer> allowedPeers,
        IWireGuardRandom random,
        IPAddress tunnelAddress,
        TimeProvider timeProvider,
        IIdentifierRandom identifiers,
        int mtu = 1420,
        ITlsStreamUpgrader? tlsUpgrader = null)
    {
        ArgumentNullException.ThrowIfNull(allowedPeers);
        ArgumentNullException.ThrowIfNull(tunnelAddress);
        peers = [.. allowedPeers];
        Server = new WireGuardProtocolServer(privateKey, peers, random, this);
        endpoint = new TunnelEndpoint(tunnelAddress, this, timeProvider, identifiers, mtu);
        Listeners = new TunnelListenerFactory(tunnelAddress, endpoint, tlsUpgrader);
    }

    /// <summary>The datagram server that answers the clients' handshakes and carries their packets.</summary>
    public WireGuardProtocolServer Server { get; }

    /// <summary>Starts servers on the tunnel's own address and ports.</summary>
    public TunnelListenerFactory Listeners { get; }

    /// <inheritdoc />
    public ValueTask ReceivePacketAsync(byte[] peerPublicKey, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken)
    {
        if (InnerSourceOf(packet.Span) is { } source && IsAllowedFor(peerPublicKey, source))
        {
            endpoint.Receive(packet.Span);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Routes a packet the endpoint wrote to the client whose allowed address is <paramref name="destination"/>; a packet nobody may receive is dropped.</summary>
    /// <param name="destination">The packet's destination address.</param>
    /// <param name="packet">The whole IPv4 or IPv6 packet.</param>
    void ITunnelPacketSink.Send(IPAddress destination, ReadOnlyMemory<byte> packet)
    {
        if (RouteOf(destination) is { } peer)
        {
            _ = DeliverAsync(peer.PublicKey, packet.ToArray());
        }
    }

    /// <summary>Resets every tunnel connection, then ends every session, so each client is told with a RST and a later datagram is ignored until it handshakes again.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            endpoint.AbortConnections();
            endpoint.EndDatagramFlows();
            Server.EndSessions();
            stopped.Cancel();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Sends one packet; a send that fails is a lost packet, which the endpoint's retransmission recovers.</summary>
    private async Task DeliverAsync(byte[] peerPublicKey, byte[] packet)
    {
        try
        {
            await Server.SendPacketAsync(peerPublicKey, packet, stopped.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Any failure of one send is a lost packet; nothing may escape a task nobody awaits.
        catch (Exception)
#pragma warning restore CA1031
        {
            // The exchange or the instance ended, or the socket failed; the packet is lost as one on a link is.
        }
    }

    private static IPAddress? InnerSourceOf(ReadOnlySpan<byte> packet)
    {
        if (packet.Length >= Ipv4PacketReader.HeaderLength && packet[0] >> 4 == 4)
        {
            return new IPAddress(packet.Slice(Ipv4SourceAddressOffset, Ipv4AddressLength));
        }

        return packet.Length >= Ipv6PacketReader.HeaderLength && packet[0] >> 4 == 6
            ? new IPAddress(packet.Slice(Ipv6SourceAddressOffset, Ipv6AddressLength))
            : null;
    }

    /// <summary>Cryptokey routing for a packet that arrived (whitepaper section 2): its source must be an address the client may use.</summary>
    private bool IsAllowedFor(byte[] peerPublicKey, IPAddress source) =>
        peers.Find(peer => peer.PublicKey.AsSpan().SequenceEqual(peerPublicKey)) is { } client
        && (client.ClientAddress is null || client.ClientAddress.Equals(source));

    /// <summary>Cryptokey routing for a packet to send: the client whose address is the destination, else the first client that may use any address.</summary>
    private WireGuardPeer? RouteOf(IPAddress destination) =>
        peers.Find(peer => destination.Equals(peer.ClientAddress)) ?? peers.Find(peer => peer.ClientAddress is null);
}
