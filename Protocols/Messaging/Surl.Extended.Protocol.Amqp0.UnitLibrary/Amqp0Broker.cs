using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp0;

/// <summary>
/// The AMQP 0-9-1 broker (ADR-0112) over the shared message bus: the connection class - the
/// protocol header, <c>start</c>/<c>start-ok</c> with the login, <c>tune</c>/<c>tune-ok</c>,
/// <c>open</c>/<c>open-ok</c> of the one virtual host <c>/</c>, heartbeats, and
/// <c>close</c>/<c>close-ok</c> both ways - and channels, exchanges, queues and the basic class.
/// </summary>
/// <remarks>
/// <para>
/// <b>The login</b> (decision 2). <c>connection.start</c> offers the policy's mechanisms for the
/// scheme and TLS state, <c>AMQPLAIN</c> right after <c>PLAIN</c>, then <c>ANONYMOUS</c> when
/// <see cref="Amqp0BrokerOptions.OffersAnonymous"/> is set. A mechanism not offered closes the
/// connection with no bytes. <c>AMQPLAIN</c>'s <c>LOGIN</c> and <c>PASSWORD</c> go to the policy as a
/// <c>PLAIN</c> response; <c>ANONYMOUS</c> is accepted at once; every other mechanism runs through
/// the policy's exchange, a challenge as <c>connection.secure</c> and an answer as
/// <c>secure-ok</c>. A refused login is answered <c>connection.close</c> 403.
/// </para>
/// <para>
/// <b>Tuning</b> (decision 3). <c>connection.tune</c> offers channel-max
/// <see cref="ChannelMax"/>, the frame-max <see cref="Amqp0FrameLimits.OfferedFrameMax"/> gives
/// for <see cref="ExchangeLimits.MaxMessageBytes"/>, and
/// <see cref="Amqp0BrokerOptions.OfferedHeartbeatSeconds"/>. A <c>tune-ok</c> above either maximum,
/// or with a nonzero frame-max below 4096, closes the connection with no bytes. With a nonzero
/// heartbeat <c>h</c>, the broker sends a heartbeat frame whenever it has written nothing for
/// <c>h</c> seconds, and closes the connection without <c>connection.close</c> when no frame has
/// arrived for <c>2h</c>.
/// </para>
/// <para>
/// <b>The virtual host</b> (decision 4). <c>connection.open</c> of <c>/</c> is answered
/// <c>open-ok</c>; any other name <c>connection.close</c> 530.
/// </para>
/// <para>
/// <b>Channels, exchanges and queues</b> (decisions 5 and 7). <c>channel.open</c> opens a channel
/// up to the negotiated channel-max; <c>channel.flow</c> holds and resumes its deliveries. The
/// default exchange routes to the bus queue the routing key names; <c>amq.direct</c>,
/// <c>amq.fanout</c>, <c>amq.headers</c>, <c>amq.match</c> and declared direct, fanout, topic and
/// headers exchanges route inside the broker onto bus queues; <c>amq.topic</c> is the bus's topic
/// space, its bindings the bus's, so a message published over another protocol reaches a queue
/// bound there with the mapped key. A headers exchange matches a binding's arguments against the
/// message's <c>headers</c>: <c>x-match</c> <c>all</c> (the default) or <c>any</c>, entries named
/// <c>x-</c> not matched, a void entry matching the header's presence; a binding with another
/// <c>x-match</c> is 406. Queues are the bus's named queues: a declare with an empty name makes
/// <c>amq.gen-</c> and 22 base64url characters, and <c>""</c> elsewhere is the channel's last
/// declared queue.
/// </para>
/// <para>
/// <b>Durable exchanges</b> (decisions 5 and 6). After <see cref="LoadExchangesAsync"/>, the
/// durable declared exchanges and their bindings are written to <see cref="Amqp0ExchangeFiles"/>
/// after each frame that changed them, before it is answered, and are there again after a restart;
/// a failed write is noted and never ends serving. Without it they last the server's life.
/// </para>
/// <para>
/// <b>The bus's files</b> (decision 6). When the bus keeps files, what a channel frame changes
/// there is written before the frame is answered, or before the <c>connection.close</c> it causes,
/// and once more when the connection ends, however it ends, so what it took and did not settle is
/// stored marked redelivered; a failed write is noted and never ends serving.
/// </para>
/// <para>
/// <b>The basic class</b> (decision 6). <c>basic.publish</c> is read with its content header and
/// body frames and stored with the native form <c>amqp0</c>; an unroutable <c>mandatory</c> (or
/// <c>immediate</c>) message is returned with <c>basic.return</c> 312, and a routed
/// <c>immediate</c> one no consumer took with 313. <c>basic.get</c> answers <c>get-ok</c> or
/// <c>get-empty</c>; <c>basic.consume</c> answers <c>consume-ok</c> before the first
/// <c>basic.deliver</c>. Delivery tags run from 1 per channel; <c>ack</c>, <c>reject</c>,
/// <c>nack</c> and <c>recover</c> settle them, and a tag not outstanding is 406; <c>recover</c>
/// without <c>requeue</c> redelivers each to its consumer under a new tag. <c>basic.qos</c>'s
/// prefetch-count and prefetch-size bound the outstanding deliveries of the channel's consumers
/// together, or with <c>global</c> the connection's, never stopping a first one and never a
/// no-ack consumer; each consumer takes at most 1000 at once.
/// Topic access refusals are 403.
/// </para>
/// <para>
/// <b>Transactions and publisher confirms</b> (decision 6). <c>tx.select</c> makes a channel
/// transacted: its publishes and its <c>ack</c>, <c>reject</c> and <c>nack</c> are buffered, in
/// order, until <c>tx.commit</c> applies them or <c>tx.rollback</c> (or the channel's close)
/// discards them, the settled deliveries outstanding again; a tag not outstanding is still 406 at
/// once, and the buffered bodies count toward <c>--max-filesize</c> with the content in progress.
/// <c>commit</c> or <c>rollback</c> on a channel not transacted is 406. <c>confirm.select</c> puts a
/// channel in confirm mode (<c>publisher_confirms</c> in <c>connection.start</c>): each publish,
/// numbered from 1, is answered <c>basic.ack</c> with <c>multiple</c> clear once routed, or
/// <c>basic.nack</c> when the bus refuses it for a bound it reached (506 outside confirm mode).
/// <c>tx.select</c> on a channel in confirm mode, and <c>confirm.select</c> on a transacted one,
/// are 406.
/// </para>
/// <para>
/// <b>Head clock</b> (decision 8; ADR-0006 Amendment 6). One clock covers the opening, from the
/// protocol header to <c>open-ok</c>. It has the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives as the broker starts to serve the
/// connection: <see cref="ExchangeLimits.HeadTimeout"/>, less the time elapsed since
/// <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/> when that is set, and none left
/// closes at once. Past it the connection closes with no further bytes and the exchange log notes
/// why. Frames after <c>open-ok</c> have no head timeout, and an infinite head timeout never fires.
/// </para>
/// <para>
/// <b>Exceptions</b> (decision 7). Before <c>open-ok</c>, every fault but a refused login (403),
/// an unknown virtual host (530) and another protocol header (answered with
/// <c>AMQP 0 0 9 1</c>) closes the connection with no further bytes, as does the head clock. After
/// <c>open-ok</c>, a channel exception is
/// <c>channel.close</c> naming the method, the channel's consumers ended and its deliveries
/// requeued; the broker then discards the channel's frames until <c>close-ok</c> or <c>close</c>.
/// A connection exception is <c>connection.close</c>: a malformed frame 501, a method whose
/// arguments do not decode 502, a method only a server sends 503, a frame on a channel not open or
/// above channel-max 504, a content frame out of sequence 505, a bound reached 506, a reused
/// consumer tag or an exchange redeclared with another type 530, and a method not served
/// (<c>exchange.bind</c> and <c>unbind</c>) 540. After a <c>close</c> it sends, the broker
/// discards every frame until <c>close-ok</c> or <c>close</c>, or for one second. The client's
/// <c>connection.close</c> is answered <c>close-ok</c>.
/// </para>
/// <para>
/// <b>The close's deadline</b> (ADR-0006 section 5 and amendment 3). Each <c>connection.close</c>
/// the broker sends for a fault, a limit or a refusal has one second from it, on the exchange's
/// <see cref="TimeProvider"/>, to be written with everything queued ahead of it and, once the close
/// has ended, to have the writes completed. Past it the broker gives up, notes that in the exchange
/// log, and ends the connection without aborting it. The <c>close</c> 320 of a cancelled exchange
/// has a one-second write deadline of its own.
/// </para>
/// </remarks>
public sealed class Amqp0Broker : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    /// <summary>The channel-max <c>connection.tune</c> offers: 256 (decision 8).</summary>
    public const ushort ChannelMax = 256;

    private readonly ISaslAuthenticationPolicy policy;
    private readonly MessageBus.MessageBus bus;
    private readonly Amqp0BrokerOptions options;
    private readonly Amqp0ExchangeTable exchanges;
    private readonly Amqp0ConsumerRegistry consumers = new();

    /// <summary>Creates a broker over <paramref name="bus"/> whose logins <paramref name="policy"/> judges.</summary>
    /// <param name="policy">Offers the mechanisms and judges each login.</param>
    /// <param name="bus">The process's shared message bus: its queues are the broker's, its topic space <c>amq.topic</c>.</param>
    /// <param name="options">The idle timeout and whether <c>ANONYMOUS</c> is offered; <see cref="Amqp0BrokerOptions.Default"/> when omitted.</param>
    public Amqp0Broker(ISaslAuthenticationPolicy policy, MessageBus.MessageBus bus, Amqp0BrokerOptions? options = null)
        : this(policy, bus, options, new Amqp0ExchangeTable())
    {
    }

    // The tests' seam: an exchange table with smaller bounds.
    internal Amqp0Broker(ISaslAuthenticationPolicy policy, MessageBus.MessageBus bus, Amqp0BrokerOptions? options, Amqp0ExchangeTable exchanges)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(bus);

        this.policy = policy;
        this.bus = bus;
        this.options = options ?? Amqp0BrokerOptions.Default;
        this.exchanges = exchanges;
    }

    /// <summary>
    /// The schemes answered: <c>amqp</c>, and <c>amqps</c>, the same exchange over implicit TLS,
    /// whose handshake the engine performs (decision 8).
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["amqp", "amqps"]);

    /// <summary>
    /// Creates the redactor that logs the <c>connection.start-ok</c> and <c>secure-ok</c> responses
    /// without their passwords and every other byte as it arrived (ADR-0182, decision 6).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for the connection, used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => new Amqp0LoginBytesRedactor();

    /// <summary>
    /// Loads the durable declared exchanges and their bindings from <paramref name="files"/>, and
    /// writes every later change to them before the frame that made it is answered (decision 6). Called once,
    /// after the data-directory lock and before any listener binds; without it everything is in memory.
    /// </summary>
    /// <param name="files">The broker's files under <c>.surl/amqp0</c>.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>A task that completes when the exchanges are loaded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The broker was loaded before, or an exchange was declared already.</exception>
    /// <exception cref="Amqp0ExchangeLoadException">The file cannot be read, does not parse, or passes a bound;
    /// the composition answers it with <c>CouldNotReadFile</c> (37).</exception>
    public Task LoadExchangesAsync(Amqp0ExchangeFiles files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        return exchanges.LoadAsync(files, cancellationToken);
    }

    /// <summary>Whether the exchanges are kept in files (<see cref="LoadExchangesAsync"/>), so they cannot be reset, snapshotted or restored.</summary>
    public bool KeepsExchangesInFiles => exchanges.IsOnDisk;

    /// <summary>
    /// Removes every declared exchange and its bindings, returning to the built-in exchanges (ADR-0159 decision 2).
    /// Open channels stay; a publish to a removed exchange is the ordinary 404 channel close.
    /// </summary>
    /// <exception cref="InvalidOperationException">The exchanges are kept in files.</exception>
    public void ResetExchanges() => exchanges.Reset();

    /// <summary>Takes an opaque deep copy of the exchanges and their bindings.</summary>
    /// <returns>A snapshot only this broker restores.</returns>
    /// <exception cref="InvalidOperationException">The exchanges are kept in files.</exception>
    public Amqp0ExchangeSnapshot TakeExchangeSnapshot() => exchanges.TakeSnapshot();

    /// <summary>Replaces the exchanges and bindings with those of <paramref name="snapshot"/>.</summary>
    /// <param name="snapshot">A snapshot this broker took.</param>
    /// <exception cref="InvalidOperationException">The exchanges are kept in files, or the snapshot is another broker's.</exception>
    public void RestoreExchanges(Amqp0ExchangeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        exchanges.Restore(snapshot);
    }

    /// <summary>Answers <paramref name="connection"/> until it ends.</summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        return new Amqp0BrokerConnection(connection, context, policy, options, bus, exchanges, consumers).ServeAsync();
    }
}
