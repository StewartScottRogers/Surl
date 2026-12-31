using System.Net;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// An exchange began: a connection was accepted or a datagram flow's first datagram arrived.
/// </summary>
/// <param name="ExchangeId">The exchange's <see cref="ExchangeContext.ExchangeId"/>.</param>
/// <param name="ListenUrl">The listen URL that accepted it, as the instance reports it, bound port included.</param>
/// <param name="Scheme">The listen URL's scheme.</param>
/// <param name="Client">The client's endpoint: the one a PROXY protocol header claimed, when one did (ADR-0239).</param>
public sealed record ExchangeStartedEvent(long? ExchangeId, string ListenUrl, string Scheme, EndPoint Client) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <summary>
    /// The real peer, when a PROXY protocol header claimed another address as <see cref="Client"/> (ADR-0239);
    /// otherwise <see langword="null"/>, and no member is written.
    /// </summary>
    public EndPoint? TransportClient { get; init; }

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(ListenUrl), ListenUrl);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Client), Client.ToString());

        if (TransportClient is not null)
        {
            writer.Text(nameof(TransportClient), TransportClient.ToString());
        }
    }
}
