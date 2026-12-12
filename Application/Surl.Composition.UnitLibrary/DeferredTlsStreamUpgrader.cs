using Surl.Networking;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <see cref="ITlsStreamUpgrader"/> of a tunnel the composition builds before the server TLS settings exist: the settings are made
/// after the servers are composed, so <see cref="Use"/> gives them once they are. Until then, and when the instance serves no TLS,
/// an upgrade throws <see cref="NotSupportedException"/>, as a tunnel with no upgrader does.
/// </summary>
public sealed class DeferredTlsStreamUpgrader : ITlsStreamUpgrader
{
    private volatile ITlsStreamUpgrader? upgrader;

    /// <summary>Makes every later upgrade run the handshake of <paramref name="settings"/>; null leaves it as it is.</summary>
    /// <param name="settings">The instance's server TLS settings, or <see langword="null"/> when it serves none.</param>
    public void Use(ServerTlsSettings? settings)
    {
        if (settings is not null)
        {
            upgrader = new TlsStreamUpgrader(settings);
        }
    }

    /// <inheritdoc />
    public Task<TlsUpgradeResult> UpgradeAsync(Stream transport, ListenUrl listenUrl, CancellationToken cancellationToken) =>
        upgrader is { } target
            ? target.UpgradeAsync(transport, listenUrl, cancellationToken)
            : throw new NotSupportedException("The instance serves no TLS, so a connection inside the tunnel cannot be upgraded.");
}
