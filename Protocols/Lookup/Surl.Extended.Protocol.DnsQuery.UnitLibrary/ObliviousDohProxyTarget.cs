using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The target an Oblivious DoH proxy is asked to forward to: the <c>targethost</c> and <c>targetpath</c> variables of the
/// proxy's URI template (RFC 9230 section 4.1; ADR-0222 decision 4).
/// </summary>
/// <param name="Host">The target's host name or address, without brackets.</param>
/// <param name="Port">The target's port; <see cref="DefaultPort"/> when the request named none.</param>
/// <param name="Path">The target's path, percent-decoded, starting with <c>/</c>.</param>
public sealed record ObliviousDohProxyTarget(string Host, int Port, string Path)
{
    /// <summary>The port of an <c>https</c> target that names none.</summary>
    public const int DefaultPort = 443;

    private const string HostName = "targethost";
    private const string PathName = "targetpath";

    /// <summary>The host as a <c>Host</c> field and an event names it: bracketed for an IPv6 address, with <c>:port</c> unless the port is 443.</summary>
    public string HostField =>
        (Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]" : Host)
        + (Port == DefaultPort ? string.Empty : ":" + Port.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Reads the target from a request's query string. A variable that is missing, repeated or empty, a host that is not a
    /// host name or address with an optional port, and a path that does not start with <c>/</c> or holds a space, a
    /// control character or a byte outside ASCII once decoded, are refused.
    /// </summary>
    /// <param name="query">The query string, without the <c>?</c>.</param>
    /// <param name="target">The target, when the query names one.</param>
    /// <returns><see langword="true"/> when <paramref name="query"/> names exactly one valid target.</returns>
    public static bool TryRead(string query, [NotNullWhen(true)] out ObliviousDohProxyTarget? target)
    {
        ArgumentNullException.ThrowIfNull(query);
        target = null;
        if (!TryReadVariables(query, out var hostText, out var pathText)
            || !IsPath(pathText)
            || !TryReadHost(hostText, out var host, out var port))
        {
            return false;
        }

        target = new ObliviousDohProxyTarget(host, port, pathText);

        return true;
    }

    // Each variable exactly once; the names and values are percent-decoded.
    private static bool TryReadVariables(string query, out string hostText, out string pathText)
    {
        var pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(SplitPair).ToList();

        return TryFindOnce(pairs, HostName, out hostText) & TryFindOnce(pairs, PathName, out pathText);
    }

    private static (string Name, string Value) SplitPair(string pair)
    {
        var separator = pair.IndexOf('=', StringComparison.Ordinal);

        return separator < 0
            ? (Uri.UnescapeDataString(pair), string.Empty)
            : (Uri.UnescapeDataString(pair[..separator]), Uri.UnescapeDataString(pair[(separator + 1)..]));
    }

    private static bool TryFindOnce(List<(string Name, string Value)> pairs, string name, out string value)
    {
        var found = pairs.Where(pair => pair.Name == name).Take(2).ToList();
        value = found.Count == 1 ? found[0].Value : string.Empty;

        return found.Count == 1;
    }

    private static bool IsPath(string text) =>
        text.StartsWith('/') && text.All(character => character is > ' ' and < '\u007f');

    // "name", "name:port", "[ipv6]" or "[ipv6]:port".
    private static bool TryReadHost(string text, out string host, out int port)
    {
        port = DefaultPort;
        host = string.Empty;
        var close = text.IndexOf(']', StringComparison.Ordinal);
        var (hostPart, portPart) = text.StartsWith('[')
            ? (close < 0 ? null : text[1..close], close < 0 ? null : text[(close + 1)..])
            : SplitAtLastColon(text);
        if (hostPart is null || portPart is null)
        {
            return false;
        }

        host = hostPart;
        var isHostValid = text.StartsWith('[') ? IsIpv6(host) : IsHostName(host);

        return isHostValid && (portPart.Length == 0 || (portPart[0] == ':' && TryReadPort(portPart[1..], out port)));
    }

    // The part before the last colon and the rest, the colon included; the whole text and "" when there is none.
    private static (string Host, string Port) SplitAtLastColon(string text)
    {
        var colon = text.LastIndexOf(':');

        return colon < 0 ? (text, string.Empty) : (text[..colon], text[colon..]);
    }

    private static bool IsIpv6(string text) =>
        IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6;

    private static bool IsHostName(string text) =>
        text.Length > 0 && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    private static bool TryReadPort(string text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= ushort.MaxValue;
}
