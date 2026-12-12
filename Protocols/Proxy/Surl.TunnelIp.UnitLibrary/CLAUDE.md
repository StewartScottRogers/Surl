# Surl.TunnelIp.UnitLibrary

The user-space IP endpoint of ADR-0219 decision 4 (BL-2708 builds the IPv4, ICMP and UDP layers; BL-2709 the passive TCP handshake, in-order data, FIN and RST; BL-2710 adds retransmission). RFC 791, 768,
792, 1071, 8200, 4443 and 9293 are the oracle (BL-2791 adds IPv6); the Curl port is never a client. References `Surl.Protocol.Abstractions.UnitLibrary` only. No sockets: the
library parses and writes bytes, and hands packets to an injected `ITunnelPacketSink`.

- `InternetChecksum` - RFC 1071 (`Add`, `Finish`, `Compute`); valid bytes sum to a checksum of 0.
- `Ipv4PacketReader` / `Ipv4PacketWriter` - 20-byte headers only. Reading names why a packet is refused (`Ipv4ReadOutcome`): truncated,
  not version 4, bad header length, options, bad header checksum, total length mismatch, fragment. Bytes after the total length are
  ignored (WireGuard pads packets). Writing sets Don't Fragment and a correct checksum, and throws `ArgumentException` for a non-IPv4
  address or a payload over 65,515 bytes (a caller's bug, never hostile input).
- `UdpDatagramReader` / `UdpDatagramWriter` - RFC 768 with the IPv4 or IPv6 pseudo-header; a received checksum of 0 means none was computed (refused over IPv6, RFC 8200 section 8.1), a
  computed 0 is written as 0xFFFF; the length field must equal the bytes given.
- `Ipv6PacketReader` / `Ipv6PacketWriter` (BL-2791) - the 40-byte header of RFC 8200 section 3. Reading names why a packet is refused (`Ipv6ReadOutcome`: truncated, not version 6, payload length beyond the bytes, fragment header, hop-by-hop/routing/destination-options/authentication header); bytes after the payload length are ignored. Writing sets traffic class and flow label 0.
- `Icmpv6Messages` (BL-2791, BL-2799) - RFC 4443 echo request (128) to echo reply (129), and the errors destination unreachable (any code; 1, 3 and 4 are named), time exceeded code 0 and parameter problem code 1 (unrecognized next header, with its pointer), each quoting the offending packet up to 1280 bytes in all, all with the checksum over the IPv6 pseudo-header. The CONNECT-IP proxy (`Surl.Extended.Protocol.Masque`) uses them.
- `IcmpMessages` - echo request to echo reply, and port unreachable quoting the offending header and its first 8 payload bytes.
- `TcpSegmentReader` / `TcpSegmentWriter` - RFC 9293 section 3.1 with the IPv4 or IPv6 pseudo-header (`TransportPseudoHeader`, shared with UDP and ICMPv6). Reading
  names why a segment is refused (`TcpReadOutcome`: truncated, bad data offset, addresses of two families, bad checksum, malformed option); only the
  MSS option is kept, other options are skipped by length, flag bits above URG are dropped. Writing sends the MSS option when given.
- `TunnelEndpoint` - `Receive` takes a packet in, answers echo, hands every valid UDP datagram for a served port to its flow (BL-2790, `ListenUdp`) and answers one for a port nobody serves with port unreachable (datagram
  listeners are `TunnelUdpListener`, one `TunnelUdpFlow` per inner address and port, see below), and hands TCP to the stack; it writes through `ITunnelPacketSink`. The endpoint speaks the family of its own address, IPv4 or IPv6, and reads by the version nibble (an IPv6 refusal is `TunnelReceiveOutcome.Ipv6Rejected` with `Ipv6Outcome`). It takes a
  `TimeProvider` (TIME-WAIT), an `IIdentifierRandom` (initial sequence numbers, ADR-0219 decision 4), the tunnel MTU (the MSS offered
  is MTU less 40, or less 60 over IPv6, where the MTU is at least 1280) and `TcpLimits`. `ListenTcp(port)` returns a `TunnelTcpListener` whose `AcceptAsync` hands out each connection
  whose final handshake ACK arrived as an `IConnection` (the WireGuard library's `TunnelListenerFactory` wraps it as an `IConnectionListener`,
  BL-2711). `AbortConnections()` resets every connection, accepted or waiting.
- Passive TCP (`TcpStack`, `TcpConnection`): SYN to a listened port gets SYN-ACK with the MSS option; a SYN to an unlistened port, a segment
  to no connection, and a bad handshake ACK get RST (RFC 9293 section 3.10.7.1); the three-way handshake, in-order data with cumulative ACK,
  FIN in both directions (FIN-WAIT-1/2, CLOSING, CLOSE-WAIT, LAST-ACK, TIME-WAIT of 2 minutes on the injected clock), RST (exact sequence
  resets, in-window gets a challenge ACK, RFC 5961) and a SYN in an open connection gets a challenge ACK. Out-of-order data inside the
  receive window is held by `ReassemblyQueue` (sorted, non-overlapping runs, at most 32, never beyond the window, so held bytes plus queued
  bytes stay within `TcpLimits.BufferBytes`) while the last ACK is repeated; a FIN ahead of a gap is remembered and taken once the gap fills.
  Data leaves in segments of at most the smaller of the peer's MSS (536 when it names none,
  never under 64) and ours, within the peer's window. One lock (`TcpStack.Gate`) covers the table and every connection; the sink is
  called under it. A connection is an `IConnection` with no peek. TLS (BL-2792, ADR-0219 decision 5): `ListenTcp(port, upgrader, listenUrl)` gives the listener an
  `ITlsStreamUpgrader`; `UpgradeToTlsAsync` hands it the connection's own bytes as a `TcpConnectionStream` (a zero-length read waits for data, as a socket's does, because `SslStream` starts with one),
  sets `TlsSession`, and from then on `ReadAsync` and `WriteAsync` go through the secured stream while `CompleteWritesAsync` and `DisposeAsync` send close_notify before the FIN. With no upgrader
  `UpgradeToTlsAsync` throws `NotSupportedException`; a second upgrade is `InvalidOperationException`. This library makes no TLS stream: its tests use a stand-in upgrader, and the real handshake is tested in the WireGuard library's tests.
- Bounds (`TcpLimits`): 1024 connections (a SYN beyond it is dropped after expired TIME-WAITs are swept), 128 established connections
  waiting for accept per listener (one more is reset), a 65,535-byte receive buffer and send buffer per connection (`WriteAsync` waits for
  space, the advertised window shrinks as the receive buffer fills).
- Timers (BL-2710): each connection owns one `ITimer` from the injected `TimeProvider`, armed by `TcpConnection.Rearm` for the next deadline.
  Retransmission follows RFC 6298 (`RetransmissionTimeout`: 1 s before a measurement, SRTT and RTTVAR, minimum 1 s, maximum 60 s, doubled on
  each expiry, Karn's rule, 3 s after a retransmitted SYN-ACK, G = 1 ms); on expiry everything unacknowledged is resent from the oldest byte
  (SYN-ACK in SYN-RECEIVED, data, then FIN), and the connection is reset (RST) after `TcpLimits.MaxRetransmissions` (15) expiries in a row,
  the count starting over when new data is acknowledged. A closed peer window stops sending; the persist timer (on the RTO, doubled) sends one
  byte of queued data into it, the retransmission timer repeats that byte, and expiries that follow an answer from the peer with a zero window
  are not counted, so a live peer is probed forever; a window that opens resends what is unacknowledged and then sends the rest. FIN-WAIT-2
  ends with RST after `TcpLimits.FinWait2Timeout` (60 s by default; ADR-0219 and RFC 9293 name no value, so it follows Linux's `tcp_fin_timeout`).
  TIME-WAIT is still swept lazily on the clock, with no timer.
- UDP flows (BL-2790; `UdpStack`, `TunnelUdpListener`, `TunnelUdpFlow`): `ListenUdp(port)` serves a port (a port space apart from TCP); the first datagram from each inner address and
  port opens a flow (`IDatagramFlow`: `FirstDatagram`, `RemoteEndPoint` the client's inner endpoint, `LocalEndPoint` the served port) that `TunnelUdpListener.AcceptFlowAsync` hands out;
  later datagrams from that endpoint reach it, others never do. `MoveToNewLocalPortAsync` takes a free port from 49152 up (RFC 1350's new transfer identifier): the flow then sends from and receives
  on it, and datagrams from its peer to the listen port are dropped while it is open; moving again releases the previous port. A datagram for a port nobody serves, or whose listener was disposed, gets
  ICMP port unreachable (`UdpPortUnreachableSent`); a datagram dropped silently is `UdpDropped`: the flow's 64-datagram inbox is full, the listener already has 128 flows waiting to be accepted, the table holds
  1024 entries (a moved flow has two), or it is for a port a flow moved to by someone else. A bad checksum is `UdpRejected`. `EndDatagramFlows()` ends every flow (reads and sends then throw `ObjectDisposedException`);
  disposing a listener ends the flows not yet accepted. A flow never times out by itself: the server disposes it. One lock covers the table; the sink is not called under it.
- Limits: no IP options, no fragment reassembly, no IPv6 extension headers, no ICMP errors in, no TTL handling; no congestion control, SACK, timestamps, window
  scaling, Nagle, delayed ACK, urgent data or simultaneous open (ADR-0219 decision 4). Retransmission resends all unacknowledged data at once
  rather than one segment (there is no SACK to say which was lost).