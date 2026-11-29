using Surl.Http2;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// The HTTPS proxy over HTTP/2 (ADR-0088 decision 6 as Amendment 9 amends it): a TLS connection
/// whose handshake agreed ALPN <c>h2</c>, what curl's <c>--proxy-http2</c> asks for, is served
/// by <see cref="Http2ConnectionServer"/>, each stream answered by
/// <see cref="Http2ProxyStreamHandler"/>.
/// </summary>
internal sealed partial class HttpProxyExchange
{
    /// <summary>The ALPN protocol ID of HTTP/2 over TLS (RFC 9113 section 3.2).</summary>
    internal const string Http2ApplicationProtocol = "h2";

    private async Task ServeHttp2Async(TlsSession tls)
    {
        context.Log.Note($"HTTPS proxy: curl's connection to the proxy is TLS ({tls.Protocol}, ALPN h2); requests are read as HTTP/2 streams.");
        var preface = new Http2ConnectionPreface();
        if (!await ReadPrefaceWithinHeadTimeoutAsync(preface))
        {
            return;
        }

        if (!preface.IsComplete)
        {
            context.Log.Note($"The {preface.BytesRead.Length} bytes read are not the HTTP/2 connection preface ALPN h2 promised; the connection closes.");

            return;
        }

        await ServeHttp2StreamsAsync(preface.BytesReadAfterPreface);
    }

    // A stream's limit answer that misses its write deadline abandons the whole connection: its
    // streams are cut off and nothing more is written, so the exchange ends at the deadline and
    // the engine's dispose closes the connection, never an abort.
    private async Task ServeHttp2StreamsAsync(ReadOnlyMemory<byte> bytesReadAfterPreface)
    {
        using var abandonment = new CancellationTokenSource();
        using var abandonmentOrExchange = CancellationTokenSource.CreateLinkedTokenSource(Cancellation, abandonment.Token);
        var connectionContext = context with { CancellationToken = abandonmentOrExchange.Token };
        var connection = new NoWritesOnceAbandonedConnection(new AlreadyReadBytesConnection(client, bytesReadAfterPreface), abandonment.Token);
        using var handler = new Http2ProxyStreamHandler(connectionContext, originConnector, authenticationSession, abandonment);
        try
        {
            await new Http2ConnectionServer(handler, connectionContext, connection).ServeAsync();
        }
        catch (OperationCanceledException) when (abandonment.IsCancellationRequested)
        {
            // The answer given up on was noted by its stream.
        }
    }

    // The preface has what the first head clock has left (ADR-0006, Amendment 6; ADR-0081
    // decision 5: the clock ends with the preface): when it runs out the connection closes with
    // no bytes written. False when it ran out.
    private async Task<bool> ReadPrefaceWithinHeadTimeoutAsync(Http2ConnectionPreface preface)
    {
        using var headTimeout = new CancellationTokenSource(TimerDelay(context.GetFirstHeadTimeLeft()), context.TimeProvider);
        using var headTimeoutOrExchange = CancellationTokenSource.CreateLinkedTokenSource(Cancellation, headTimeout.Token);
        try
        {
            await preface.ReadAsync(client, headTimeoutOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (!Cancellation.IsCancellationRequested)
        {
            context.Log.Note($"The HTTP/2 connection preface was not complete within the head timeout ({preface.BytesRead.Length} bytes read); the connection closes.");

            return false;
        }
    }
}
