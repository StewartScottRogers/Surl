using System.Net;
using Surl.Cli;
using Surl.Output;
using Surl.Extended.Protocol.Masque;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The MASQUE proxy's CONNECT-IP tunnel as one instance holds it (ADR-0216 decision 5, BL-2883): the addresses from
/// <c>--masque-address</c> and <c>--masque-client-address</c>, the one <see cref="MasqueTunnelListeners"/> that serves every listen URL
/// whose host is the tunnel address, and the TLS upgrader that factory is given.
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
        if (!ServesMasque(commandLine))
        {
            return null;
        }

        var settings = MasqueIpSettings.Default with
        {
            AllowedRanges = AllowedRangesOf(commandLine),
            TunnelAddress = commandLine.MasqueAddress ?? DefaultAddress,
            ClientAddress = commandLine.MasqueClientAddress ?? DefaultClientAddress,
        };
        var upgrader = new DeferredTlsStreamUpgrader();
        return new MasqueTunnelComposition(settings, new MasqueTunnelListeners(settings, timeProvider, identifiers, upgrader), upgrader);
    }

    /// <summary>
    /// Writes the warning that <c>--proxy-allow-origin</c> widens what the tunnel relays to beyond loopback, from the info level up,
    /// when a <c>masque</c> listen URL is served (ADR-0216 decision 3, BL-2895).
    /// </summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || commandLine.ProxyAllowedOrigins.Count == 0 || !ServesMasque(commandLine))
        {
            return;
        }

        var ranges = string.Join(", ", commandLine.ProxyAllowedOrigins.Select(origin => origin.ToString()));
        log.WriteLine($"surl: warning: --proxy-allow-origin: the MASQUE tunnel relays to {ranges} as well as loopback");
    }

    private static bool ServesMasque(SurlCommandLine commandLine) =>
        commandLine.ListenUrls.Any(listenUrl => listenUrl.Scheme == MasqueHttp3ProtocolServer.Scheme);

    // Loopback, then every --proxy-allow-origin range as the proxy's allowed-origin rule reads them; * is every address of both families.
    private static List<(IPAddress Network, int PrefixLength)> AllowedRangesOf(SurlCommandLine commandLine)
    {
        List<(IPAddress Network, int PrefixLength)> ranges = [.. MasqueIpSettings.Default.AllowedRanges];
        foreach (var origin in commandLine.ProxyAllowedOrigins)
        {
            if (origin.AdmitsEveryAddress)
            {
                ranges.Add((IPAddress.Any, 0));
                ranges.Add((IPAddress.IPv6Any, 0));
            }
            else
            {
                ranges.Add((origin.Network, origin.PrefixLength));
            }
        }

        return ranges;
    }
}
