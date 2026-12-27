using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The memcached server (ADR-0234): reads each connection's text-protocol commands in order and
/// answers each in turn from one <see cref="MemcachedItems"/> cache.
/// </summary>
/// <remarks>
/// <para>
/// <b>Commands</b> (decision 2): <c>get</c>, <c>gets</c>, <c>gat</c>, <c>gats</c>, <c>set</c>,
/// <c>add</c>, <c>replace</c>, <c>append</c>, <c>prepend</c>, <c>cas</c>, <c>delete</c>,
/// <c>incr</c>, <c>decr</c>, <c>touch</c>, <c>flush_all</c>, <c>version</c>, <c>verbosity</c>,
/// <c>stats</c> and <c>quit</c>. Any other line is <c>ERROR</c> and the connection stays open, but
/// one that ends as an HTTP request line does closes it.
/// </para>
/// <para>
/// <b>Login</b> (decision 5). Unless <see cref="MemcachedServerOptions.AllowsAnonymous"/>, a
/// connection logs in with a <c>set</c> whose data begins <c>name password</c>, and every other
/// line before that is <c>CLIENT_ERROR unauthenticated</c>. Where no login is needed, a right
/// login under the key <c>auth</c> is answered and stored nowhere.
/// </para>
/// <para>
/// <b>Limits</b> (decision 10). No complete first line and data block within the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives, or none of a later command within the
/// head timeout of its first byte, closes the connection with no bytes, as a line past its bound
/// does. A connection past the connection limits is answered <c>ERROR Too many open connections</c>.
/// </para>
/// </remarks>
public sealed class MemcachedServer : IConnectionProtocolServer, IConnectionRefusalWriter, IExchangeBytesRedactingServer
{
    /// <summary>
    /// The longest the reply that closes a connection for a limit, a login past 16384 bytes, waits to be written and
    /// the connection half-closed before it is closed anyway (ADR-0006 section 5).
    /// </summary>
    public static readonly TimeSpan LimitRefusalWriteDeadline = TimeSpan.FromSeconds(1);

    private readonly MemcachedServerOptions options;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly IAuthenticationPolicy optionalLoginPolicy;
    private readonly MemcachedItems items;
    private readonly MemcachedStatistics statistics;

    /// <summary>Creates a server over <paramref name="items"/>.</summary>
    /// <param name="options">Who may use the server.</param>
    /// <param name="authenticationPolicy">Judges the login a connection must make.</param>
    /// <param name="optionalLoginPolicy">
    /// Judges the login under the key <c>auth</c> where no login is needed: one over the same
    /// accounts with anonymous use off, plain-text logins allowed and no fault plan.
    /// </param>
    /// <param name="items">The cache every connection shares.</param>
    /// <param name="timeProvider">The clock <c>stats</c> reads its <c>uptime</c> and <c>time</c> from.</param>
    public MemcachedServer(
        MemcachedServerOptions options,
        IAuthenticationPolicy authenticationPolicy,
        IAuthenticationPolicy optionalLoginPolicy,
        MemcachedItems items,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(optionalLoginPolicy);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(timeProvider);

        this.options = options;
        this.authenticationPolicy = authenticationPolicy;
        this.optionalLoginPolicy = optionalLoginPolicy;
        this.items = items;
        statistics = new MemcachedStatistics(items, timeProvider);
    }

    /// <summary>
    /// The schemes answered: <c>memcached</c>, and <c>memcacheds</c>, the same exchange over implicit
    /// TLS, whose handshake the engine performs.
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["memcached", "memcacheds"]);

    /// <summary>
    /// Creates the redactor that writes a login's data block and its length as <c>****</c> in the
    /// exchange log (ADR-0234 decision 6).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new MemcachedReceivedBytesRedactor(needsLogin: !options.AllowsAnonymous);

    /// <summary>Answers every command on <paramref name="connection"/> until the connection ends.</summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var logins = new MemcachedLogins(authenticationPolicy, optionalLoginPolicy, context, connection, options.AllowsPlaintextAuth);
        var answers = new MemcachedCommandAnswers(connection, context, items, statistics);
        var served = new MemcachedServerConnection(
            connection, context, logins, answers, statistics, items, needsLogin: !options.AllowsAnonymous);
        statistics.ConnectionOpened();

        try
        {
            await served.ServeAsync();
        }
        finally
        {
            statistics.ConnectionClosed();
        }
    }

    /// <summary>
    /// Answers a connection past <c>--max-connections</c> or <c>--max-connections-per-address</c>
    /// with <c>ERROR Too many open connections</c>, memcached's own line, then closes it.
    /// </summary>
    /// <param name="connection">The refused connection.</param>
    /// <param name="refusal">Which limit refused it; both are answered alike.</param>
    /// <param name="cancellationToken">Ends the write.</param>
    /// <returns>A task that completes when the refusal is written.</returns>
    public async ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await connection.WriteAsync("ERROR Too many open connections\r\n"u8.ToArray(), cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }
}
