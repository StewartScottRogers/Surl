using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads the <c>--wireguard-*</c> options by ADR-0219 decision 3 and checks them with each other and the listen URLs.
/// A key is base64 of 32 bytes, as <c>wg genkey</c> and <c>wg pubkey</c> write it. Every refusal is
/// <see cref="SurlExitCode.FailedInit"/> and none names a key: a reason is a fixed text, so no private or preshared key,
/// and no file path of one, reaches a message. The key files are read when surl starts, not while parsing.
/// </summary>
internal static class WireGuardOptionReader
{
    /// <summary>The scheme a listen URL names the WireGuard peer by (ADR-0219 decision 1).</summary>
    public const string Scheme = "wireguard";

    /// <summary>The most <c>--wireguard-peer</c> options one run holds (ADR-0219 decision 3).</summary>
    public const int MaxPeers = 64;

    /// <summary>The lowest tunnel MTU (ADR-0219 decision 3).</summary>
    public const int MinMtu = 576;

    /// <summary>The highest tunnel MTU (ADR-0219 decision 3).</summary>
    public const int MaxMtu = 1500;

    /// <summary>The peer's own tunnel address unless <c>--wireguard-address</c> gives another.</summary>
    public static readonly IPAddress DefaultAddress = IPAddress.Parse("10.77.0.1");

    /// <summary>A public key that is not 32 bytes of base64.</summary>
    public const string BadPublicKey = "the public key must be 32 bytes of base64, 44 characters, as wg pubkey writes it";

    /// <summary>A client address that is not an IPv4 or IPv6 address.</summary>
    public const string BadClientAddress = "the client address must be an IPv4 or IPv6 address";

    /// <summary>A <c>--wireguard-preshared-key</c> that is not <c>&lt;public key&gt;=&lt;file&gt;</c>.</summary>
    public const string NeedsKeyAndFile = "needs <public key>=<file>";

    /// <summary>A tunnel address that is not an IPv4 or IPv6 address.</summary>
    public const string BadTunnelAddress = "the tunnel address must be an IPv4 or IPv6 address";

    /// <summary>A tunnel address that is loopback, unspecified, broadcast, multicast or link-local.</summary>
    public const string UnusableTunnelAddress = "the tunnel address must not be loopback, unspecified, broadcast, multicast or link-local";

    /// <summary>An MTU that is not a whole number from 576 to 1500.</summary>
    public const string BadMtu = "the MTU must be 576 to 1500";

    /// <summary>A <c>--wireguard-*</c> option with no <c>wireguard</c> listen URL.</summary>
    public const string NeedsAListenUrl = "(2) the --wireguard-* options need a wireguard:// listen URL";

    /// <summary>A <c>--wireguard-peer</c> past <see cref="MaxPeers"/>.</summary>
    public const string TooManyPeers = "(2) --wireguard-peer: no more than 64 clients";

    /// <summary>A second <c>--wireguard-peer</c> of one public key.</summary>
    public const string DuplicatePeer = "(2) --wireguard-peer: a client of that public key is already given";

    /// <summary>A <c>--wireguard-preshared-key</c> for a public key no <c>--wireguard-peer</c> gives.</summary>
    public const string PresharedKeyForUnlistedPeer = "(2) --wireguard-preshared-key: the public key is not a --wireguard-peer";

    /// <summary>A second <c>--wireguard-preshared-key</c> of one public key.</summary>
    public const string DuplicatePresharedKey = "(2) --wireguard-preshared-key: a preshared key for that public key is already given";

    /// <summary>No <c>--wireguard-peer</c> and no <c>--wireguard-accept-any-peer</c>: nobody the peer would talk to.</summary>
    public const string NeedsAPeer = "(2) the wireguard peer needs a --wireguard-peer or --wireguard-accept-any-peer";

    /// <summary>A tunnel address that a <c>--wireguard-peer</c> client uses too.</summary>
    public const string TunnelAddressIsAClientAddress = "(2) --wireguard-address: a --wireguard-peer client uses that address";

    private const int KeyByteCount = 32;
    private const int KeyTextLength = 44;

    /// <summary><see cref="ReadPeer"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredWireGuardPeer> Peer = new(
        ReadPeer,
        new("client", "<public key>[,<client address>]: the public key as base64 of 32 bytes (44 characters), then an IPv4 or IPv6 address; without an address every address is allowed"));

    /// <summary><see cref="ReadPresharedKey"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredWireGuardPresharedKey> PresharedKey = new(
        ReadPresharedKey,
        new("client key file", "<public key>=<file>: the public key as base64 of 32 bytes (44 characters), then the file holding the preshared key"));

    /// <summary><see cref="ReadAddress"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<IPAddress> Address = new(
        ReadAddress,
        new("address", "an IPv4 or IPv6 address that is not loopback, unspecified, broadcast, multicast or link-local"));

    /// <summary><see cref="ReadMtu"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<int> Mtu = new(
        ReadMtu,
        new("bytes", "576 to 1500, digits only"));

    /// <summary>Reads one <c>--wireguard-peer</c> argument, split at its first <c>,</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The client, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadPeer(string argument, out ConfiguredWireGuardPeer value)
    {
        value = new(string.Empty, null);
        var comma = argument.IndexOf(',', StringComparison.Ordinal);
        var keyText = comma < 0 ? argument : argument[..comma];
        if (!TryReadKey(keyText, out var key))
        {
            return BadPublicKey;
        }

        if (comma < 0)
        {
            value = new(key, null);
            return null;
        }

        if (!IPAddress.TryParse(argument[(comma + 1)..], out var address))
        {
            return BadClientAddress;
        }

        value = new(key, address);
        return null;
    }

    /// <summary>
    /// Reads one <c>--wireguard-preshared-key</c> argument: a 44-character public key, a <c>=</c>, then the file. The key
    /// is cut by its length, not at the first <c>=</c>, because base64 pads with <c>=</c>.
    /// </summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The key file of the client, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadPresharedKey(string argument, out ConfiguredWireGuardPresharedKey value)
    {
        value = new(string.Empty, string.Empty);
        if (argument.Length <= KeyTextLength + 1 || argument[KeyTextLength] != '=')
        {
            return NeedsKeyAndFile;
        }

        if (!TryReadKey(argument[..KeyTextLength], out var key))
        {
            return BadPublicKey;
        }

        value = new(key, argument[(KeyTextLength + 1)..]);
        return null;
    }

    /// <summary>Reads <c>--wireguard-address</c>: an IPv4 or IPv6 address a tunnel can use.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The address, when accepted; the unspecified address otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadAddress(string argument, out IPAddress value)
    {
        value = IPAddress.Any;
        if (!IPAddress.TryParse(argument, out var address))
        {
            return BadTunnelAddress;
        }

        if (IsUnusableTunnelAddress(address))
        {
            return UnusableTunnelAddress;
        }

        value = address;
        return null;
    }

    /// <summary>Reads <c>--wireguard-mtu</c>: digits only, <see cref="MinMtu"/> to <see cref="MaxMtu"/>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The MTU, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadMtu(string argument, out int value)
    {
        var accepted = int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value is >= MinMtu and <= MaxMtu;
        value = accepted ? value : 0;
        return accepted ? null : BadMtu;
    }

    /// <summary>
    /// Refuses the <c>--wireguard-*</c> options and listen URLs that cannot work together, in this order: any option without a
    /// <c>wireguard</c> listen URL, a client past <see cref="MaxPeers"/>, a client given twice, a preshared key for a client no
    /// option lists or given twice, no client and no <c>--wireguard-accept-any-peer</c>, then a tunnel address a client uses.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <param name="listenUrls">Every listen URL the line serves.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        // A wireguard listen URL is checked even with no option: without a client the peer would answer nobody.
        var reason = listenUrls.Any(listenUrl => listenUrl.Scheme == Scheme)
            ? FindClientConflict(commandLine)
            : IsGiven(commandLine) ? NeedsAListenUrl : null;
        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, reason);
    }

    private static string? FindClientConflict(SurlCommandLine commandLine)
    {
        var peerKeys = commandLine.WireGuardPeers.Select(peer => peer.PublicKey).ToList();
        if (peerKeys.Count > MaxPeers)
        {
            return TooManyPeers;
        }

        if (peerKeys.Distinct(StringComparer.Ordinal).Count() != peerKeys.Count)
        {
            return DuplicatePeer;
        }

        var presharedKeys = commandLine.WireGuardPresharedKeys.Select(key => key.PublicKey).ToList();
        if (presharedKeys.Any(key => !peerKeys.Contains(key)))
        {
            return PresharedKeyForUnlistedPeer;
        }

        if (presharedKeys.Distinct(StringComparer.Ordinal).Count() != presharedKeys.Count)
        {
            return DuplicatePresharedKey;
        }

        if (peerKeys.Count == 0 && !commandLine.WireGuardAcceptAnyPeer)
        {
            return NeedsAPeer;
        }

        var tunnelAddress = commandLine.WireGuardAddress ?? DefaultAddress;
        return commandLine.WireGuardPeers.Any(peer => tunnelAddress.Equals(peer.ClientAddress)) ? TunnelAddressIsAClientAddress : null;
    }

    private static bool IsGiven(SurlCommandLine commandLine) =>
        commandLine.WireGuardPrivateKeyFile is not null
        || commandLine.WireGuardPeers.Count > 0
        || commandLine.WireGuardPresharedKeys.Count > 0
        || commandLine.WireGuardAddress is not null
        || commandLine.WireGuardMtu is not null
        || commandLine.WireGuardAcceptAnyPeer
        || commandLine.WireGuardSeed is not null;

    /// <summary>Reads a key's text as 32 bytes of base64 and spells it canonically, so two spellings of one key compare equal.</summary>
    private static bool TryReadKey(string text, out string canonical)
    {
        canonical = string.Empty;
        Span<byte> bytes = stackalloc byte[KeyByteCount];
        if (text.Length != KeyTextLength || !Convert.TryFromBase64String(text, bytes, out var written) || written != KeyByteCount)
        {
            return false;
        }

        canonical = Convert.ToBase64String(bytes);
        return true;
    }

    private static bool IsUnusableTunnelAddress(IPAddress address) =>
        IPAddress.IsLoopback(address)
        || address.Equals(IPAddress.Any)
        || address.Equals(IPAddress.IPv6Any)
        || address.Equals(IPAddress.Broadcast)
        || IsMulticast(address)
        || IsLinkLocal(address);

    private static bool IsMulticast(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetworkV6 ? address.IsIPv6Multicast : address.GetAddressBytes()[0] is >= 224 and <= 239;

    private static bool IsLinkLocal(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }
}
