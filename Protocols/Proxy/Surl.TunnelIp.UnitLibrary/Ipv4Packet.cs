using System.Net;

namespace Surl.TunnelIp;

/// <summary>An IPv4 packet without options and without fragmentation (RFC 791, as ADR-0219 scopes it).</summary>
/// <param name="Source">The sending address.</param>
/// <param name="Destination">The receiving address.</param>
/// <param name="Protocol">The protocol number of the payload; see <see cref="Ipv4Protocols"/>.</param>
/// <param name="Identification">The identification field.</param>
/// <param name="TimeToLive">The time to live.</param>
/// <param name="Payload">The bytes after the 20-byte header.</param>
public sealed record Ipv4Packet(
    IPAddress Source,
    IPAddress Destination,
    byte Protocol,
    ushort Identification,
    byte TimeToLive,
    ReadOnlyMemory<byte> Payload);
