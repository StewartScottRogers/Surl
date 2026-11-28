namespace Surl.Extended.Protocol.Nats;

/// <summary>
/// What the composition tells the NATS server beyond its exchange limits (ADR-0113 decisions 2,
/// 5 and 7).
/// </summary>
public sealed record NatsServerOptions
{
    /// <summary>
    /// How many of the server's PINGs may go unanswered: at an interval when this many are,
    /// the server sends <c>-ERR 'Stale Connection'</c> and closes instead of another PING.
    /// </summary>
    public const int MaxUnansweredPings = 2;

    /// <summary>
    /// The most bytes written to one connection and not yet taken by its transport, 64 MiB (the
    /// NATS server's default <c>max_pending</c>). One delivery or line at a time may pass it
    /// uncounted (ADR-0113 amendment 1); past it while that one waits, the connection is a slow
    /// consumer, cut off with <c>-ERR 'Slow Consumer'</c> (ADR-0113 decision 7).
    /// </summary>
    public const long MaxPendingBytes = 64L * 1024 * 1024;

    /// <summary>The PING interval when the idle timeout is off: 120 seconds.</summary>
    public static readonly TimeSpan PingIntervalWithoutIdleTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How long the server has to write an <c>-ERR</c> it closes the connection after, and to
    /// complete its writes: one second (ADR-0006 section 5 and amendment 3). It runs from the
    /// error and covers the bytes queued ahead of it; for <c>-ERR 'Slow Consumer'</c> it runs from
    /// the cut-off, which discards them. Past it the connection is closed all the same, never
    /// aborted.
    /// </summary>
    public static readonly TimeSpan ClosingErrorWriteDeadline = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a <c>natss</c> connection waits after accept for the client to speak first: a byte
    /// within it is a TLS-first client; none means the server sends INFO first. 50 milliseconds,
    /// the NATS server's fallback delay for <c>handshake_first: auto</c> (ADR-0113 decision 6).
    /// </summary>
    public static readonly TimeSpan TlsFirstWait = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// The longest a <c>natss</c> connection waits for the client's TLS handshake after INFO when
    /// the head timeout is off: the longest wait a timer takes, about 49.7 days.
    /// </summary>
    public static readonly TimeSpan LongestTlsHandshakeWait = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>The options when nothing is given: an idle timeout of 120 seconds, logins required.</summary>
    public static NatsServerOptions Default { get; } = new();

    /// <summary>
    /// ADR-0006's <c>--idle-timeout</c>: 120 seconds unless given; zero or
    /// <see cref="Timeout.InfiniteTimeSpan"/> when it is off.
    /// </summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Whether <c>--allow-anonymous</c> was given, so INFO says <c>auth_required: false</c>.
    /// Whether a CONNECT without credentials is served is still the authentication policy's call.
    /// </summary>
    public bool AllowsAnonymous { get; init; }

    /// <summary>
    /// How often the server sends its own PING once CONNECT is accepted: a quarter of
    /// <see cref="IdleTimeout"/>, or <see cref="PingIntervalWithoutIdleTimeout"/> when it is off.
    /// </summary>
    public TimeSpan PingInterval => IdleTimeout > TimeSpan.Zero ? IdleTimeout / 4 : PingIntervalWithoutIdleTimeout;

    /// <summary>
    /// The slow-consumer bound in force: <see cref="MaxPendingBytes"/>, lowered only by unit tests.
    /// </summary>
    internal long PendingBytesLimit { get; init; } = MaxPendingBytes;

    /// <summary>
    /// The longest MSG or HMSG, message line and CR LF included, that is delivered:
    /// <see cref="Array.MaxLength"/>, lowered only by unit tests.
    /// </summary>
    internal int LongestDeliveryBytes { get; init; } = Array.MaxLength;
}
