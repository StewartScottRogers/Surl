namespace Surl.TunnelIp;

/// <summary>A UDP datagram (RFC 768).</summary>
/// <param name="SourcePort">The sending port.</param>
/// <param name="DestinationPort">The receiving port.</param>
/// <param name="Payload">The bytes after the 8-byte header.</param>
public sealed record UdpDatagram(ushort SourcePort, ushort DestinationPort, ReadOnlyMemory<byte> Payload);
