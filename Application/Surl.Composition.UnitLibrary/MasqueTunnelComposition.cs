using System.Net;
using Surl.Cli;
using Surl.Extended.Protocol.Masque;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The MASQUE proxy's CONNECT-IP tunnel as one instance holds it (ADR-0216 decision 5, BL-2883): the addresses from
/// <c>--masque-address</c> and <c>--masque-client-address</c>, the one <see cref="MasqueTunnelListeners"/> that serves every listen URL
/// whose host is the proxy address, and the TLS upgrader that factory is given.
/// </summary>
/// <param name="Settings">The tunnel addresses, which the <c>masque</c> server and <paramref name="Listeners"/> are both built from.</param>
/// <param name="Listeners">The listener factory of the tunnel listen URLs.</param>
/// <param name="TlsUpgrader">Gets its settings once the server TLS is composed.</param>
public sealed record MasqueTunnelComposition(MasqueIpSettings Settings, MasqueTunnelListeners Listeners, DeferredTlsStreamUpgrader TlsUpgrader)
{
    private static readonly IPAddress DefaultAddress = IPAddress.Parse("10.78.0.1");
    private static readonly IPAddress DefaultClientAddress = IPAddress.Parse("10.78.0.2");

    /// <summary>
    /// Builds the tunnel for an instance that serves a <c>masque</c> listen URL; the options' defaults are <c>10.78.0.1</c> and <c>10.78.0.2</c>.
    /// </summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="timeProvider">The clock of the tunnel's TCP timers.</param>
    /// <param name="identifiers">Where the tunnel's TCP initial sequence numbers come from.</param>
    /// <returns>The tunnel, or <see langword="null"/> when no <c>masque</c> listen URL is served.</returns>
    public static MasqueTunnelComposition? Compose(SurlCommandLine commandLine, TimeProvider timeProvider, IIdentifierRandom identifiers)
    {
        if (!commandLine.ListenUrls.Any(listenUrl => listenUrl.Scheme == MasqueProtocolServer.Scheme))
        {
            return null;
        }

        var settings = MasqueIpSettings.Default with
        {
            ProxyAddress = commandLine.MasqueAddress ?? DefaultAddress,
            ClientAddress = commandLine.MasqueClientAddress ?? DefaultClientAddress,
        };
        var upgrader = new DeferredTlsStreamUpgrader();
        return new MasqueTunnelComposition(settings, new MasqueTunnelListeners(settings, timeProvider, identifiers, upgrader), upgrader);
    }
}
