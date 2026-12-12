using Surl.Extended.Protocol.DnsQuery;
using Surl.Http2;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Serves the connection side of <c>dns</c>: a listen URL marked <see cref="ListenUrl.IsDnsOverHttps"/>
/// (which <see cref="DnsTransportComposition"/> sets for <c>--dns-transport https</c>) is DNS over HTTPS
/// (RFC 8484, ADR-0092 decision 5), every other one is DNS over TCP or TLS. The serving engine picks one
/// connection server per scheme, and both answer <c>dns</c>, so this one picks per exchange.
/// </summary>
/// <remarks>
/// A connection whose handshake agreed ALPN <c>h2</c> is served as HTTP/2 from its first bytes; any
/// other (<c>http/1.1</c> or none) as HTTP/1.1, both by one <see cref="DnsOverHttpsHandler"/> over the
/// zones, which also answers as an Oblivious DoH target and proxy when given the ones --odoh-target and --odoh-proxy compose (ADR-0222).
/// There is no DoH over HTTP/3 (ADR-0086 decision 6).
/// <para>
/// On HTTP/2 the first head clock (ADR-0006, Amendment 6) covers the client's connection preface and ends
/// with it: a preface not complete within <see cref="ExchangeContext.GetFirstHeadTimeLeft"/>, read as
/// serving starts, closes the connection with no bytes and a note in the exchange log. A time left longer
/// than a timer can wait is treated as none. On HTTP/1.1 the head clock is <see cref="Http1ConnectionServer"/>'s.
/// </para>
/// </remarks>
internal sealed class DnsConnectionRoutingProtocolServer(
    IConnectionProtocolServer streamServer,
    DnsZoneSet zones,
    bool allowZoneTransfer,
    IAuthenticationPolicy? authenticationPolicy = null,
    ObliviousDohTarget? obliviousTarget = null,
    ObliviousDohProxy? obliviousProxy = null) : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    private const string Http2ApplicationProtocol = "h2";

    private static readonly TimeSpan LongestTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    /// <summary>The server for DNS over TCP and TLS, which answers every listen URL that is not DNS over HTTPS.</summary>
    internal IConnectionProtocolServer StreamServer => streamServer;

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes => streamServer.Schemes;

    /// <summary>
    /// Creates the redactor that withholds <c>Authorization</c> and API-key values of DNS over HTTPS requests
    /// (HTTP/1.1 heads or HTTP/2 header blocks) and passes DNS over TCP and TLS bytes through (ADR-0182; BL-1469).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => new DnsConnectionBytesRedactor();

    /// <inheritdoc/>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);
        if (!context.ListenUrl.IsDnsOverHttps)
        {
            return streamServer.ServeAsync(connection, context);
        }

        var handler = new DnsOverHttpsHandler(zones, context, allowZoneTransfer, authenticationPolicy?.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context)), obliviousTarget, obliviousProxy);
        return connection.TlsSession is { ApplicationProtocol: Http2ApplicationProtocol }
            ? ServeHttp2Async(handler, connection, context)
            : new Http1ConnectionServer(handler, context).ServeAsync(connection);
    }

    // The client preface is read first, as HttpProtocolServer does; bytes that are not the preface close the
    // connection with none written, and so does a preface not complete within the first head clock.
    private static async Task ServeHttp2Async(DnsOverHttpsHandler handler, IConnection connection, ExchangeContext context)
    {
        var preface = new Http2ConnectionPreface();
        if (await ReadPrefaceWithinFirstHeadClockAsync(preface, connection, context) && preface.IsComplete)
        {
            await new Http2ConnectionServer(handler, context, new AlreadyReadBytesConnection(connection, preface.BytesReadAfterPreface)).ServeAsync();
        }
    }

    // False when the time the first head clock had left ran out first; the clock ends with the preface
    // (ADR-0006, Amendment 6). A cancellation of the exchange itself is thrown on.
    private static async Task<bool> ReadPrefaceWithinFirstHeadClockAsync(Http2ConnectionPreface preface, IConnection connection, ExchangeContext context)
    {
        using var headTimeout = new CancellationTokenSource(TimerDelay(context.GetFirstHeadTimeLeft()), context.TimeProvider);
        using var headTimeoutOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        try
        {
            await preface.ReadAsync(connection, headTimeoutOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note($"The HTTP/2 connection preface was not complete within the head timeout ({preface.BytesRead.Length} bytes read); closed with no bytes.");

            return false;
        }
    }

    // A time left longer than a timer can wait never fires in practice, so it is treated as none.
    private static TimeSpan TimerDelay(TimeSpan timeLeft) =>
        timeLeft > LongestTimerDelay ? Timeout.InfiniteTimeSpan : timeLeft;
}
