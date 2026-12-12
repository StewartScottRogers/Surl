using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Unicode;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The two URI templates the proxy serves (RFC 9298 section 2, RFC 9484 section 3; ADR-0216 decision 3), their own defaults:
/// <c>/.well-known/masque/udp/{target_host}/{target_port}/</c> and <c>/.well-known/masque/ip/{target}/{ipproto}/</c>.
/// </summary>
internal static class MasqueUriTemplates
{
    /// <summary>The <c>connect-udp</c> template's constant part (RFC 9298 section 2).</summary>
    public const string UdpPrefix = "/.well-known/masque/udp/";

    /// <summary>The <c>connect-ip</c> template's constant part (RFC 9484 section 3).</summary>
    public const string IpPrefix = "/.well-known/masque/ip/";

    // The characters of a DNS name, an IPv4 literal and an IPv6 literal.
    private static readonly SearchValues<char> HostCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._:");

    private const string Any = "*";
    private const int VariableCount = 2;
    private const int PercentEscapeLength = 3;
    private const int HexDigitCount = 2;

    /// <summary>
    /// Classifies <paramref name="target"/> (the <c>:path</c>, its query ignored) against the templates served under
    /// <paramref name="pathPrefix"/>. A path fits a template when it holds exactly its two variables and the closing <c>/</c>.
    /// </summary>
    /// <param name="target">The <c>:path</c>.</param>
    /// <param name="pathPrefix">The listen URL's path, under which both templates are served; empty or <c>/</c> for the root.</param>
    /// <returns>What the path is, and for a <c>connect-udp</c> target its host and port.</returns>
    public static MasquePathClass Classify(string target, string pathPrefix)
    {
        var path = target.Split('?')[0];
        var root = pathPrefix.TrimEnd('/');
        if (VariablesAfter(path, root + UdpPrefix) is { } udpVariables)
        {
            return ParseUdpVariables(udpVariables);
        }

        return VariablesAfter(path, root + IpPrefix) is { } ipVariables ? ParseIpVariables(ipVariables) : MasquePathClass.Outside;
    }

    // The two variables between the prefix and the closing slash, or null when the path is not of that shape.
    private static string[]? VariablesAfter(string path, string prefix)
    {
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var parts = path[prefix.Length..].Split('/');
        return parts.Length == VariableCount + 1 && parts[VariableCount].Length == 0 ? parts[..VariableCount] : null;
    }

    private static MasquePathClass ParseUdpVariables(string[] variables)
    {
        var host = PercentDecode(variables[0]);
        var port = PercentDecode(variables[1]);
        return host is not null && port is not null && IsHost(host) && TryParsePort(port, out var number)
            ? new MasquePathClass(MasquePathKind.UdpTarget, host, number)
            : MasquePathClass.MalformedUdp;
    }

    // RFC 9484 section 3: target is "*", an IP literal or a DNS name; ipproto is "*" or a number 0 to 255.
    private static MasquePathClass ParseIpVariables(string[] variables)
    {
        var target = PercentDecode(variables[0]);
        var ipProtocol = PercentDecode(variables[1]);
        if (target is null || ipProtocol is null || !IsIpTarget(target) || !TryParseIpProtocol(ipProtocol, out var number))
        {
            return MasquePathClass.MalformedIp;
        }

        return new MasquePathClass(MasquePathKind.IpTemplate, target, number);
    }

    // "*", a DNS name, an IP literal, or an IP prefix "address/length" whose bits past the length are zero (RFC 9484 section 4.6, Figure 6).
    private static bool IsIpTarget(string target)
    {
        var slash = target.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return target == Any || IsHost(target);
        }

        var addressText = target[..slash];
        if (!IPAddress.TryParse(addressText, out var address)
            || !IsDottedQuadOrColonForm(address, addressText)
            || !int.TryParse(target.AsSpan(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return length <= bytes.Length * 8 && Enumerable.Range(length, (bytes.Length * 8) - length).All(bit => (bytes[bit / 8] & (0x80 >> (bit % 8))) == 0);
    }

    private static bool IsDottedQuadOrColonForm(IPAddress address, string text) =>
        address.AddressFamily == AddressFamily.InterNetworkV6 ? !text.Contains('%', StringComparison.Ordinal) : text == address.ToString();

    private static bool TryParseIpProtocol(string text, out int ipProtocol)
    {
        if (text == Any)
        {
            ipProtocol = MasquePathClass.AnyIpProtocol;
            return true;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ipProtocol) && ipProtocol <= byte.MaxValue;
    }

    // RFC 9298 section 2: variables are percent-encoded; an IPv6 literal's colons arrive as %3A. Decoded once; null for a bad escape or non-UTF-8 bytes.
    private static string? PercentDecode(string text)
    {
        var bytes = new List<byte>(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '%')
            {
                if (text[index] > sbyte.MaxValue)
                {
                    return null;
                }

                bytes.Add((byte)text[index]);
                continue;
            }

            if (index + PercentEscapeLength > text.Length
                || !byte.TryParse(text.AsSpan(index + 1, HexDigitCount), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var decoded))
            {
                return null;
            }

            bytes.Add(decoded);
            index += HexDigitCount;
        }

        var decodedBytes = bytes.ToArray();
        return Utf8.IsValid(decodedBytes) ? Encoding.UTF8.GetString(decodedBytes) : null;
    }

    // A DNS name, an IPv4 literal or an IPv6 literal without brackets or zone (RFC 9298 section 2).
    private static bool IsHost(string host) =>
        host.Length > 0
        && !host.AsSpan().ContainsAnyExcept(HostCharacters)
        && (!host.Contains(':', StringComparison.Ordinal) || IsIpv6Literal(host));

    private static bool IsIpv6Literal(string host) =>
        IPAddress.TryParse(host, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6;

    // RFC 9298 section 2: 1 to 65535, decimal digits only.
    private static bool TryParsePort(string text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= ushort.MaxValue;
}
