# Surl.TunnelIp.UnitLibrary

The user-space IP endpoint of ADR-0219 decision 4 (BL-2708 builds the IPv4, ICMP and UDP layers; BL-2709 the passive TCP handshake, in-order data, FIN and RST; BL-2710 adds retransmission). RFC 791, 768,
792, 1071 and 9293 are the oracle; the Curl port is never a client. References `Surl.Protocol.Abstractions.UnitLibrary` only. No sockets: the
library parses and writes bytes, and hands packets to an injected `ITunnelPacketSink`.

- `InternetChecksum` - RFC 1071 (`Add`, `Finish`, `Compute`); valid bytes sum to a checksum of 0.
- `Ipv4PacketReader` / `Ipv4PacketWriter` - 20-byte headers only. Reading names why a packet is refused (`Ipv4ReadOutcome`): truncated,
  not version 4, bad header length, options, bad header checksum, total length mismatch, fragment. Bytes after the total length are
  ignored (WireGuard pads packets). Writing sets Don't Fragment and a correct checksum, and throws `ArgumentException` for a non-IPv4
  address or a payload over 65,515 bytes (a caller's bug, never hostile input).
- `UdpDatagramReader` / `UdpDatagramWriter` - RFC 768 with the IPv4 pseudo-header; a received checksum of 0 means none was computed, a
  computed 0 is written as 0xFFFF; the length field must equal the bytes given.
- `IcmpMessages` - echo request to echo reply, and port unreachable quoting the offending header and its first 8 payload bytes.
- `TcpSegmentReader` / `TcpSegmentWriter` - RFC 9293 section 3.1 with the IPv4 pseudo-header (`TransportPseudoHeader`, shared with UDP). Reading
  names why a segment is refused (`TcpReadOutcome`: truncated, bad data offset, non-IPv4 address, bad checksum, malformed option); only the
  MSS option is kept, other options are skipped by length, flag bits above URG are dropped. Writing sends the MSS option when given.
- `TunnelEndpoint` - `Receive` takes a packet in, answers echo, answers every valid UDP datagram with port unreachable (datagram
  listeners are a filed task), and hands TCP to the stack; it writes through `ITunnelPacketSink`. IPv6 is BL-2791. It takes a
  `TimeProvider` (TIME-WAIT), an `IIdentifierRandom` (initial sequence numbers, ADR-0219 decision 4), the tunnel MTU (the MSS offered
  is MTU less 40) and `TcpLimits`. `ListenTcp(port)` returns a `TunnelTcpListener` whose `AcceptAsync` hands out each connection
  whose final handshake ACK arrived as an `IConnection` (BL-2711 wraps it as an `IConnectionListener`).
- Passive TCP (`TcpStack`, `TcpConnection`): SYN to a listened port gets SYN-ACK with the MSS option; a SYN to an unlistened port, a segment
  to no connection, and a bad handshake ACK get RST (RFC 9293 section 3.10.7.1); the three-way handshake, in-order data with cumulative ACK,
  FIN in both directions (FIN-WAIT-1/2, CLOSING, CLOSE-WAIT, LAST-ACK, TIME-WAIT of 2 minutes on the injected clock), RST (exact sequence
  resets, in-window gets a challenge ACK, RFC 5961) and a SYN in an open connection gets a challenge ACK. Out-of-order data is dropped and
  the last ACK repeated (BL-2710 keeps it). Data leaves in segments of at most the smaller of the peer's MSS (536 when it names none,
  never under 64) and ours, within the peer's window. One lock (`TcpStack.Gate`) covers the table and every connection; the sink is
  called under it. A connection is a plain `IConnection`: no peek, no TLS upgrade (`UpgradeToTlsAsync` throws
  `NotSupportedException` until the `ITlsStreamUpgrader` task).
- Bounds (`TcpLimits`): 1024 connections (a SYN beyond it is dropped after expired TIME-WAITs are swept), 128 established connections
  waiting for accept per listener (one more is reset), a 65,535-byte receive buffer and send buffer per connection (`WriteAsync` waits for
  space, the advertised window shrinks as the receive buffer fills).
- Limits: no IP options, no fragment reassembly, no IPv6, no ICMP errors in, no TTL handling. TCP has no retransmission, no zero-window persist
  probe and no timers yet (BL-2710), so a lost segment stalls the connection and a peer that never finishes a close keeps its connection
  (FIN-WAIT-2) until the limit; no congestion control, SACK, timestamps, window scaling, Nagle, delayed ACK, urgent data or simultaneous open
  (ADR-0219 decision 4).