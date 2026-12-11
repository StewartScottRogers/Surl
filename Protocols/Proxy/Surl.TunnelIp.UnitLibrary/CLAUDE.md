# Surl.TunnelIp.UnitLibrary

The user-space IP endpoint of ADR-0219 decision 4 (BL-2708 builds the IPv4, ICMP and UDP layers; passive TCP follows). RFC 791, 768,
792 and 1071 are the oracle; the Curl port is never a client. References `Surl.Protocol.Abstractions.UnitLibrary` only. No sockets: the
library parses and writes bytes, and hands packets to an injected `ITunnelPacketSink`.

- `InternetChecksum` - RFC 1071 (`Add`, `Finish`, `Compute`); valid bytes sum to a checksum of 0.
- `Ipv4PacketReader` / `Ipv4PacketWriter` - 20-byte headers only. Reading names why a packet is refused (`Ipv4ReadOutcome`): truncated,
  not version 4, bad header length, options, bad header checksum, total length mismatch, fragment. Bytes after the total length are
  ignored (WireGuard pads packets). Writing sets Don't Fragment and a correct checksum, and throws `ArgumentException` for a non-IPv4
  address or a payload over 65,515 bytes (a caller's bug, never hostile input).
- `UdpDatagramReader` / `UdpDatagramWriter` - RFC 768 with the IPv4 pseudo-header; a received checksum of 0 means none was computed, a
  computed 0 is written as 0xFFFF; the length field must equal the bytes given.
- `IcmpMessages` - echo request to echo reply, and port unreachable quoting the offending header and its first 8 payload bytes.
- `TunnelEndpoint` - `Receive` takes a packet in, answers echo and answers every valid UDP datagram with port unreachable (datagram
  listeners are a filed task), ignores TCP for now, and writes through `ITunnelPacketSink`. IPv6 is BL-2791. It takes no
  `TimeProvider` or random yet because nothing here needs them; the TCP task adds them.
- Limits: no IP options, no fragment reassembly, no IPv6, no ICMP errors in, no TTL handling.
