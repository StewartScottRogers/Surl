namespace Surl.Http2;

/// <summary>
/// Serves the extended <c>CONNECT</c> requests (RFC 8441) of one <c>:protocol</c> (ADR-0227 decision 1): what a
/// server hands <see cref="Http2ConnectionServer"/> so that its <c>SETTINGS</c> carry
/// <c>SETTINGS_ENABLE_CONNECT_PROTOCOL</c> 1. It knows nothing of the protocol the tunnel speaks: the
/// connection hands it a name match and a stream, as <c>Surl.Http3</c>'s <c>IHttp3ExtendedConnectHandler</c> does.
/// </summary>
public interface IHttp2ExtendedConnectHandler
{
    /// <summary>The <c>:protocol</c> value this handler serves, e.g. <c>websocket</c>, compared byte for byte.</summary>
    string Protocol { get; }

    /// <summary>
    /// Serves one session: answers its extended <c>CONNECT</c> (a 2xx accepts it), then exchanges bytes as
    /// <c>DATA</c> until it ends. The connection calls it once per extended <c>CONNECT</c> whose
    /// <c>:protocol</c> is <see cref="Protocol"/>, on the request stream's task, so it ends the stream like
    /// any <see cref="IHttp2StreamHandler"/> does.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancelled when the client resets the stream or the connection ends.</param>
    /// <returns>A task that completes when the session is over.</returns>
    Task ServeSessionAsync(Http2ExtendedConnectSession session, CancellationToken cancellationToken);
}
