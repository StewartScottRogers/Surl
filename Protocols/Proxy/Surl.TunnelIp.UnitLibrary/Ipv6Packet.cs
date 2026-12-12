using System.Net;

namespace Surl.TunnelIp;

/// <summary>An IPv6 packet without extension headers (RFC 8200, as ADR-0219 scopes it).</summary>
/// <param name="Source">The sending address.</param>
/// <param name="Destination">The receiving address.</param>
/// <param name="NextHeader">The protocol number of the payload; see <see cref="Ipv6NextHeaders"/>.</param>
/// <param name="HopLimit">The hop limit.</param>
/// <param name="Payload">The bytes after the 40-byte header.</param>
public sealed record Ipv6Packet(
    IPAddress Source,
    IPAddress Destination,
    byte NextHeader,
    byte HopLimit,
    ReadOnlyMemory<byte> Payload);
