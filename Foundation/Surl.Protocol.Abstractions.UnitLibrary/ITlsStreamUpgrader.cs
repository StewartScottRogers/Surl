namespace Surl.Protocol.Abstractions;

/// <summary>
/// Runs the server side of a TLS handshake over a duplex <see cref="Stream"/> that is not a socket, so a connection that arrives some
/// other way - inside a WireGuard tunnel - can serve a secure scheme (ADR-0219 decision 5). Protocol servers and the tunnel never
/// construct an <c>SslStream</c>; <c>Surl.Networking</c> implements this over the same handshake a socket listener runs, so the
/// certificate, the ALPN protocol IDs and the TLS versions are those of the listener's TLS settings.
/// </summary>
public interface ITlsStreamUpgrader
{
    /// <summary>
    /// Runs the server handshake over <paramref name="transport"/>. A failed handshake leaves the transport open for the caller to close.
    /// </summary>
    /// <param name="transport">The connection's plaintext bytes as a duplex stream; the TLS records are read from and written to it.</param>
    /// <param name="listenUrl">The listen URL the connection was accepted for; its scheme picks the ALPN protocol IDs offered.</param>
    /// <param name="cancellationToken">Cuts the handshake off.</param>
    /// <returns>The secured stream, the negotiated session and the way to send close_notify.</returns>
    /// <exception cref="TlsHandshakeException">The handshake failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the handshake off.</exception>
    Task<TlsUpgradeResult> UpgradeAsync(Stream transport, ListenUrl listenUrl, CancellationToken cancellationToken);
}
