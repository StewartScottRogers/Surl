using System.Net;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// What a protocol server is told about one exchange. The serving engine creates a fresh one
/// for every exchange (ADR-0004, section 5).
/// </summary>
/// <param name="ExchangeId">
/// A number the engine gives each exchange, from 1, unique for the life of the process.
/// </param>
/// <param name="ListenUrl">The listen URL whose listener accepted the exchange, with its bound port set.</param>
/// <param name="LocalEndPoint">The connection's or flow's local endpoint when the exchange began.</param>
/// <param name="RemoteEndPoint">
/// The connection's or flow's remote endpoint when the exchange began. Behind a PROXY protocol header it is
/// the client the header claims (ADR-0239): a label, never proof of where the connection comes from.
/// </param>
/// <param name="Log">Where the exchange's events go.</param>
/// <param name="TimeProvider">The one clock: every timeout and every date a server writes comes from it.</param>
/// <param name="CancellationToken">
/// Cancelled when the engine gives up on the exchange. The server passes it to every
/// <see cref="IConnection"/> and <see cref="IDatagramFlow"/> call.
/// </param>
public sealed record ExchangeContext(
    long ExchangeId,
    ListenUrl ListenUrl,
    EndPoint LocalEndPoint,
    EndPoint RemoteEndPoint,
    IExchangeLog Log,
    TimeProvider TimeProvider,
    CancellationToken CancellationToken)
{
    /// <summary>
    /// Which of the server's schemes this exchange is: the listen URL's scheme.
    /// </summary>
    public string Scheme => ListenUrl.Scheme;

    /// <summary>
    /// The real peer of the connection or flow, whatever a PROXY protocol header claims (ADR-0239, section 4):
    /// <see cref="RemoteEndPoint"/> unless the engine sets it. Every check of where a peer is, FTP's
    /// data-connection checks among them, uses this and not <see cref="RemoteEndPoint"/>.
    /// </summary>
    public EndPoint TransportRemoteEndPoint
    {
        get => field ?? RemoteEndPoint;
        init;
    }

    /// <summary>
    /// The hardening limits the server enforces on this exchange (ADR-0006, section 6):
    /// <see cref="ExchangeLimits.Default"/> unless the engine sets others.
    /// </summary>
    public ExchangeLimits Limits { get; init; } = ExchangeLimits.Default;

    /// <summary>
    /// The <see cref="System.TimeProvider.GetTimestamp"/> value of <see cref="TimeProvider"/> at which
    /// the first head clock started, or <see langword="null"/>, the default, when the exchange carries
    /// no start (ADR-0006, Amendment 6). On a new connection that one clock is to cover an implicit-TLS
    /// handshake, whatever a server reads to choose how to read the first head, and the first head,
    /// except as the amendment's decision 5 lists. An in-protocol TLS upgrade is to have a head timeout
    /// of its own (except one already inside a head clock, decision 4), and every later head the whole
    /// <see cref="ExchangeLimits.HeadTimeout"/>. The serving engine sets it on every connection
    /// exchange it hands a server, after any <c>Accept</c>-stage delay fault and before an implicit-TLS
    /// handshake, and on no datagram exchange.
    /// </summary>
    public long? FirstHeadClockStartTimestamp { get; init; }

    /// <summary>
    /// Opens the exchange's FTP data connections (ADR-0052, decision 9):
    /// <see cref="RefusingDataConnectionOpener.Instance"/>, which refuses every one, unless the
    /// engine sets another.
    /// </summary>
    public IDataConnectionOpener DataConnections { get; init; } = RefusingDataConnectionOpener.Instance;

    /// <summary>
    /// Where the server publishes what happened on its instance's event stream (ADR-0124, decision 1):
    /// <see cref="DiscardingSurlEventPublisher.Instance"/>, which publishes nothing, unless the engine
    /// sets another.
    /// </summary>
    public ISurlEventPublisher Events { get; init; } = DiscardingSurlEventPublisher.Instance;

    /// <summary>
    /// The fault plan the server asks whether to misbehave (ADR-0124, decision 4):
    /// <see cref="EmptyFaultPlan.Instance"/>, which finds no fault, unless the engine sets another.
    /// </summary>
    public IFaultPlan Faults { get; init; } = EmptyFaultPlan.Instance;

    /// <summary>
    /// The exchange's idle clock, which a server pauses while a command-stage fault delay holds the
    /// exchange (ADR-0124, decision 4; ADR-0141): <see cref="NoIdleClock.Instance"/>, which does
    /// nothing, unless the engine sets the exchange's own.
    /// </summary>
    public IIdleClock IdleClock { get; init; } = NoIdleClock.Instance;

    /// <summary>
    /// Where the server draws the bytes of non-secret generated identifiers for this exchange
    /// (ADR-0124, decision 6): a cryptographic source, which gives different identifiers every run,
    /// unless the engine sets a seeded one. Never draw anything secret from it; see
    /// <see cref="IIdentifierRandom"/>.
    /// </summary>
    public IIdentifierRandom Identifiers { get; init; } = RandomNumberGeneratorIdentifierRandom.Instance;

    /// <summary>
    /// Where the code serving the exchange, such as its DTLS, QUIC or HTTP/3 code, reports the bytes it
    /// holds in the clear (ADR-0169, decision 3): <see cref="DiscardingDecryptedBytesSink.Instance"/>,
    /// which discards them, unless the engine sets another.
    /// </summary>
    public IDecryptedBytesSink DecryptedBytes { get; init; } = DiscardingDecryptedBytesSink.Instance;

    /// <summary>
    /// Cancelled when the engine gives up on every exchange at shutdown (ADR-0059):
    /// <see cref="CancellationToken.None"/> unless the engine sets it. It cancels
    /// <see cref="CancellationToken"/> too; a server reads it only to tell shutdown from a limit.
    /// </summary>
    public CancellationToken ShutdownToken { get; init; }

    /// <summary>
    /// Whether the engine cancelled the exchange for a limit - the idle timeout or the maximum
    /// exchange duration - rather than at shutdown: <see cref="CancellationToken"/> is cancelled
    /// and <see cref="ShutdownToken"/> is not. A server that is so cancelled may write its
    /// protocol's farewell on a short deadline of its own, never on
    /// <see cref="CancellationToken"/> (ADR-0006, section 5; ADR-0059).
    /// </summary>
    public bool IsCancelledForALimit =>
        CancellationToken.IsCancellationRequested && !ShutdownToken.IsCancellationRequested;

    /// <summary>
    /// How long the client has left, now, to complete the exchange's first head (ADR-0006,
    /// Amendment 6). These servers time their first head with it: the HTTP/1.x servers through
    /// <c>HttpConnectionReader</c>, the HTTP server and proxy's HTTP/2 preface, gRPC, FTP, SMTP, IMAP,
    /// POP3 (through <c>CrlfLineReader</c>), Gopher, LDAP, MQTT, SMB, Redis, AMQP 0-9-1, AMQP 1.0, Kafka,
    /// MQTT 5, STOMP, XMPP and the DNS connection router. Every later head gets the whole
    /// <see cref="ExchangeLimits.HeadTimeout"/>; a server not named here times its first head as the
    /// amendment's decision 5 says or does not call this.
    /// </summary>
    /// <returns>
    /// <see cref="Timeout.InfiniteTimeSpan"/> when the head timeout is that. Otherwise the whole head
    /// timeout when <see cref="FirstHeadClockStartTimestamp"/> is <see langword="null"/>, and else the
    /// head timeout less the time <see cref="TimeProvider"/> says has elapsed since that timestamp,
    /// never less than <see cref="TimeSpan.Zero"/>.
    /// </returns>
    public TimeSpan GetFirstHeadTimeLeft()
    {
        var headTimeout = Limits.HeadTimeout;

        if (headTimeout == Timeout.InfiniteTimeSpan || FirstHeadClockStartTimestamp is not { } startTimestamp)
        {
            return headTimeout;
        }

        var timeLeft = headTimeout - TimeProvider.GetElapsedTime(startTimestamp);

        return timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero;
    }
}
