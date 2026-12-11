namespace Surl.Protocol.Abstractions;

/// <summary>
/// A tunnel session changed state: it was established, rekeyed or ended (ADR-0219 decision 6). The WireGuard peer
/// publishes it with the session's counters at that moment. It holds no key, nonce or packet bytes: the peer's public
/// key is public and is the only identity it names.
/// </summary>
/// <param name="ExchangeId">The exchange the session belongs to, when it has one.</param>
/// <param name="Scheme">The scheme of the tunnel's listener (<c>wireguard</c>).</param>
/// <param name="PeerPublicKey">The client's public key in base64.</param>
/// <param name="State">One of <see cref="Established"/>, <see cref="Rekeyed"/> or <see cref="Ended"/>.</param>
/// <param name="PacketsReceived">The transport packets received on the session so far.</param>
/// <param name="PacketsSent">The transport packets sent on the session so far.</param>
/// <param name="BytesReceived">The tunnelled bytes received on the session so far.</param>
/// <param name="BytesSent">The tunnelled bytes sent on the session so far.</param>
public sealed record TunnelSessionEvent(
    long? ExchangeId,
    string Scheme,
    string PeerPublicKey,
    string State,
    long PacketsReceived,
    long PacketsSent,
    long BytesReceived,
    long BytesSent) : SurlEvent
{
    /// <summary>The state of a session whose key was confirmed.</summary>
    public const string Established = "established";

    /// <summary>The state of a session that was replaced by a new key.</summary>
    public const string Rekeyed = "rekeyed";

    /// <summary>The state of a session that expired, or ended with the instance or a reset.</summary>
    public const string Ended = "ended";

    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(PeerPublicKey), PeerPublicKey);
        writer.Text(nameof(State), State);
        writer.Number(nameof(PacketsReceived), PacketsReceived);
        writer.Number(nameof(PacketsSent), PacketsSent);
        writer.Number(nameof(BytesReceived), BytesReceived);
        writer.Number(nameof(BytesSent), BytesSent);
    }
}
