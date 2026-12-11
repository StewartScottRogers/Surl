using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

namespace Surl.Protocol.Ssh;

/// <summary>
/// Which destinations a logged-in client may open <c>direct-tcpip</c> channels to (RFC 4254,
/// section 7.2; ADR-0051 Amendment 3 decisions 2 and 3): loopback always, widened by each
/// destination listed. It judges the host text and port in the channel request; the origin
/// connector's own <c>AllowedOriginRule</c> judges the addresses a name resolves to.
/// </summary>
/// <remarks>
/// A destination is <c>*</c> (every host and port) or <c>&lt;host&gt;[:&lt;ports&gt;]</c>: a host is a
/// DNS name (matched exactly, without regard to case, no wildcard), an IPv4 or IPv6 address, or
/// an address with <c>/prefix</c>, an IPv6 address in brackets when ports follow; ports are
/// <c>&lt;port&gt;</c>, <c>&lt;low&gt;-&lt;high&gt;</c> or <c>*</c>, 1 to 65535, absent meaning any port. The
/// rule is immutable; <see cref="TryWithDestination"/> returns a wider one.
/// </remarks>
public sealed class SshForwardingRule
{
    private const int LowestPort = 1;
    private const int HighestPort = 65535;

    private static readonly Destination[] Loopback =
    [
        ParseKnown("127.0.0.0/8"),
        ParseKnown("::1"),
        ParseKnown("localhost"),
    ];

    private readonly bool admitsEveryDestination;
    private readonly IReadOnlyList<Destination> listed;

    private SshForwardingRule(bool admitsEveryDestination, IReadOnlyList<Destination> listed)
    {
        this.admitsEveryDestination = admitsEveryDestination;
        this.listed = listed;
    }

    /// <summary>
    /// The rule that admits loopback (<c>127.0.0.0/8</c>, <c>::1</c> and <c>localhost</c>) on any port and nothing else.
    /// </summary>
    public static SshForwardingRule LoopbackOnly { get; } = new(false, []);

    /// <summary>
    /// Whether a <c>*</c> destination was listed, so every host and port is admitted.
    /// </summary>
    public bool AdmitsEveryDestination => admitsEveryDestination;

    /// <summary>
    /// The address ranges the listed destinations name, a single address as a range of one, in the
    /// order listed; loopback and the listed names are not among them.
    /// </summary>
    public IReadOnlyList<(IPAddress Network, int PrefixLength)> ListedAddressRanges =>
        [.. listed.Where(destination => destination.Network is not null).Select(destination => (destination.Network!, destination.PrefixLength))];

    /// <summary>
    /// Reads <paramref name="destination"/> and, when it is one, widens this rule by it.
    /// </summary>
    /// <param name="destination">The destination, as <c>--tcp-forwarding-destination</c> takes it.</param>
    /// <param name="widened">This rule widened by the destination.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> is a destination.</returns>
    public bool TryWithDestination(string destination, [NotNullWhen(true)] out SshForwardingRule? widened)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (destination == "*")
        {
            widened = new SshForwardingRule(true, listed);

            return true;
        }

        var parsed = TryParse(destination);
        widened = parsed is null ? null : new SshForwardingRule(admitsEveryDestination, [.. listed, parsed]);

        return widened is not null;
    }

    /// <summary>
    /// Whether a client may open a channel to <paramref name="host"/> on <paramref name="port"/>.
    /// </summary>
    /// <param name="host">The host text of the channel request: a name, or an address (brackets are ignored).</param>
    /// <param name="port">The port of the channel request.</param>
    /// <returns><see langword="true"/> when a destination admits it; a port outside 1 to 65535 is never admitted.</returns>
    public bool Admits(string host, uint port)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (port is < LowestPort or > HighestPort)
        {
            return false;
        }

        if (admitsEveryDestination)
        {
            return true;
        }

        var text = host.Length > 1 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;
        var address = TryParseAddress(text);

        return Loopback.Concat(listed).Any(destination => destination.Admits(address, text, (int)port));
    }

    private static Destination ParseKnown(string text) => TryParse(text)!;

    private static Destination? TryParse(string text)
    {
        return TrySplit(text, out var host, out var ports)
            && TryParsePorts(ports, out var lowPort, out var highPort)
            ? TryParseHost(host, lowPort, highPort)
            : null;
    }

    // A bracketed host ends at its bracket; otherwise one colon splits host from ports, and more
    // than one is a bare IPv6 address with no ports.
    private static bool TrySplit(string text, out string host, out string? ports)
    {
        host = text;
        ports = null;
        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']', StringComparison.Ordinal);
            host = close < 0 ? string.Empty : text[1..close];
            var rest = close < 0 ? string.Empty : text[(close + 1)..];
            ports = rest.Length > 1 && rest[0] == ':' ? rest[1..] : null;

            return host.Length > 0 && (rest.Length == 0 || ports is not null);
        }

        if (text.Count(letter => letter == ':') == 1)
        {
            var colon = text.IndexOf(':', StringComparison.Ordinal);
            host = text[..colon];
            ports = text[(colon + 1)..];
        }

        return host.Length > 0;
    }

    private static bool TryParsePorts(string? ports, out int lowPort, out int highPort)
    {
        lowPort = LowestPort;
        highPort = HighestPort;
        if (ports is null or "*")
        {
            return true;
        }

        var dash = ports.IndexOf('-', StringComparison.Ordinal);
        var low = dash < 0 ? ports : ports[..dash];
        var high = dash < 0 ? ports : ports[(dash + 1)..];

        return TryParsePort(low, out lowPort) && TryParsePort(high, out highPort) && lowPort <= highPort;
    }

    private static bool TryParsePort(string text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= LowestPort and <= HighestPort;

    private static Destination? TryParseHost(string host, int lowPort, int highPort)
    {
        var slash = host.IndexOf('/', StringComparison.Ordinal);
        var addressText = slash < 0 ? host : host[..slash];
        var address = TryParseAddress(addressText);
        if (address is null)
        {
            return slash < 0 && IsName(host) ? new Destination(null, 0, host, lowPort, highPort) : null;
        }

        var bits = address.GetAddressBytes().Length * 8;
        var prefix = bits;
        var isPrefixed = slash < 0 || int.TryParse(host[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out prefix);

        return isPrefixed && prefix <= bits ? new Destination(address, prefix, null, lowPort, highPort) : null;
    }

    // Text with a dot or colon that is an address, and no zone, is one; a v4-mapped one is the IPv4 address.
    private static IPAddress? TryParseAddress(string text)
    {
        var looksLikeAddress = (text.Contains('.', StringComparison.Ordinal) || text.Contains(':', StringComparison.Ordinal))
            && !text.Contains('%', StringComparison.Ordinal);

        return looksLikeAddress && IPAddress.TryParse(text, out var address) ? Normalize(address) : null;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    // Letters, digits, hyphen, underscore and dot, not starting or ending with a dot or hyphen,
    // and not made of digits and dots alone (that is a malformed IPv4 address).
    private static bool IsName(string text) =>
        text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' or '.')
        && text[0] is not ('.' or '-')
        && text[^1] is not ('.' or '-')
        && !text.All(letter => char.IsAsciiDigit(letter) || letter == '.');

    private sealed record Destination(IPAddress? Network, int PrefixLength, string? Name, int LowPort, int HighPort)
    {
        public bool Admits(IPAddress? address, string host, int port) =>
            port >= LowPort
            && port <= HighPort
            && (address is null
                ? string.Equals(Name, host, StringComparison.OrdinalIgnoreCase)
                : Network is not null && IsInRange(address, Network, PrefixLength));

        private static bool IsInRange(IPAddress address, IPAddress network, int prefixLength)
        {
            var addressBytes = address.GetAddressBytes();
            var networkBytes = network.GetAddressBytes();
            var wholeBytes = prefixLength / 8;
            var remainingBits = prefixLength % 8;

            return addressBytes.Length == networkBytes.Length
                && addressBytes.AsSpan(0, wholeBytes).SequenceEqual(networkBytes.AsSpan(0, wholeBytes))
                && (remainingBits == 0 || ((addressBytes[wholeBytes] ^ networkBytes[wholeBytes]) >> (8 - remainingBits)) == 0);
        }
    }
}
