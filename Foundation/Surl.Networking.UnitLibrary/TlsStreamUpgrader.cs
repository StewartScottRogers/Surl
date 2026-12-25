using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The <see cref="ITlsStreamUpgrader"/> over <see cref="ServerTlsHandshake"/>: the handshake a socket listener runs, applied to a stream
/// that is not a socket (a connection inside a WireGuard tunnel, ADR-0219 decision 5). The settings are a listener's own, so the
/// certificate selection (<c>--cert</c> or the throwaway one of <c>--self-signed</c>), the accepted TLS versions, client-certificate
/// verification and TLS-SRP accounts are the same as for the same scheme on a socket. The settings stay the caller's to dispose.
/// </summary>
public sealed class TlsStreamUpgrader : ITlsStreamUpgrader
{
    private readonly ServerTlsSettings settings;

    /// <summary>Creates the upgrader for connections served under <paramref name="settings"/>.</summary>
    /// <param name="settings">The TLS settings of the listener whose connections are upgraded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    public TlsStreamUpgrader(ServerTlsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        this.settings = settings;
    }

    /// <inheritdoc />
    public async Task<TlsUpgradeResult> UpgradeAsync(Stream transport, ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(listenUrl);

        var handshake = ServerTlsHandshake.ForListener(settings, listenUrl)!;
        var (securedStream, session) = await handshake.AuthenticateAsync(transport, cancellationToken).ConfigureAwait(false);

        var readable = UncancelledReadStream.Around(securedStream);

        return new TlsUpgradeResult(readable, session, token => TlsCloseNotify.SendAsync(readable, token));
    }
}
