namespace Surl.Http2;

/// <summary>
/// One extended <c>CONNECT</c> session (RFC 8441; ADR-0227 decision 1), as its
/// <see cref="IHttp2ExtendedConnectHandler"/> sees it: the request stream that opened it.
/// </summary>
/// <remarks>
/// The handler answers with <see cref="RequestStream"/>'s <c>WriteHeadersAsync</c> (a 2xx accepts the session)
/// and then the stream is the tunnel: <c>ReadBodyAsync</c> reads the client's <c>DATA</c> (its end, whole or
/// early, is the client's <c>END_STREAM</c> or <c>RST_STREAM</c>, which <c>HasRequestBodyEndedEarly</c> tells
/// apart), <c>WriteDataAsync</c> writes <c>DATA</c> under flow control, and an orderly close is
/// <c>WriteDataAsync</c> with <c>endStream</c> while an abort is <c>ResetAsync</c> with
/// <see cref="Http2ErrorCode.Cancel"/> (RFC 8441 section 5).
/// </remarks>
public sealed class Http2ExtendedConnectSession
{
    /// <summary>Opens the session the extended <c>CONNECT</c> on <paramref name="requestStream"/> asks for.</summary>
    /// <param name="requestStream">The <c>CONNECT</c>'s request stream.</param>
    internal Http2ExtendedConnectSession(Http2RequestStream requestStream) => RequestStream = requestStream;

    /// <summary>The <c>CONNECT</c>'s request stream, to answer the request, to carry the bytes and to end the session.</summary>
    public Http2RequestStream RequestStream { get; }

    /// <summary>The <c>CONNECT</c>'s head; <see cref="Http2RequestHead.Protocol"/> is the handler's <c>:protocol</c>.</summary>
    public Http2RequestHead Head => RequestStream.Head;
}
