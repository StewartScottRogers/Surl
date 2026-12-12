# Surl.Extended.Protocol.Masque.UnitLibrary

An extended server (ADR-0083, ADR-0210 kind C): the MASQUE proxy of ADR-0216, over HTTP/3. Upstream curl has no
MASQUE option, so it is judged by RFC 9298 (CONNECT-UDP), RFC 9297 (HTTP Datagrams and the Capsule Protocol), RFC 9220
(extended CONNECT), RFC 9221 (QUIC DATAGRAM) and RFC 9209 (`Proxy-Status`), never by the Curl port, and its unit tests
replay bytes written from those specifications. `SURL_EXTENSIONS=0` turns it off.

It references `Surl.Protocol.Abstractions`, `Surl.Http3` and `Surl.Quic`, and no other protocol server;
`ProtocolIsolationTests` allows it those three and `Surl.TunnelIp` (for CONNECT-IP, BL-2689). It constructs no socket:
the outbound UDP flow comes from `IUdpOriginConnector` (BL-2685), which also applies the allowed-target rule.

CONNECT-IP (BL-2689, RFC 9484, ADR-0216 decision 5) is `MasqueConnectIpHandler` and `MasqueIpTunnel`, beside the CONNECT-UDP
files below: after `200` the tunnel writes `ADDRESS_ASSIGN` (`MasqueIpSettings.ClientAddress`, default `10.78.0.2`, prefix 32)
and `ROUTE_ADVERTISEMENT` (`MasqueIpScope`: the allowed ranges narrowed to the request's `target` prefix or address and
`ipproto`; IPv6 targets are refused, `502`, unless the tunnel carries IPv6 (below); names are refused until a resolver exists). An `ADDRESS_REQUEST` is answered per
request ID (the first IPv4 request for no address or the assigned one is granted, every other gets `0.0.0.0/32` or `::/128`,
RFC 9484 section 4.7.2); a malformed one, or one with no address, resets the stream `H3_MESSAGE_ERROR`. IPv4 packets (context ID
0): UDP is relayed through `IUdpOriginConnector`, one flow per (source port, destination, destination port), at most 64, idle
120 s; echo to `MasqueIpSettings.ProxyAddress` (`10.78.0.1`) is answered; ICMP elsewhere, malformed packets, fragments and a
wrong source are dropped; the rest get ICMP destination unreachable (13 outside the scope, a refused destination, a 65th flow or
TCP; 2 for another protocol; 3 for UDP to the proxy; 1 for an unreachable one) or time exceeded (TTL 0 or 1). The packet codecs
are `Surl.TunnelIp`'s; the ICMP error messages are `MasqueIcmpErrors`'. The routes are `MasqueIpSettings.AllowedRanges` until
BL-2797 and the composition derive them from the allowed-target rule.

IPv6 in CONNECT-IP (BL-2799, RFC 9484 sections 4.7 and 6, RFC 8200, RFC 4443) is on only when `MasqueIpSettings.IsIpv6Enabled`: it has
`ProxyAddressV6` and `ClientAddressV6` (`MasqueIpSettings.DefaultWithIpv6` is `fd78::1`, `fd78::2` and `::1/128` also allowed; `Default`
has none, so a tunnel carries no IPv6 and an IPv6 packet is dropped, as before BL-2799). Then the first `ADDRESS_ASSIGN` carries both
addresses (request ID 0, prefix 32 and 128), `ROUTE_ADVERTISEMENT` lists the IPv4 ranges then the IPv6 ones (`MasqueIpScope.Ranges6`; an IPv6
`target` narrows only the IPv6 side, an IPv4 one only the IPv4 side), and one `ADDRESS_REQUEST` of each version is granted when it asks for no
address or the assigned one. An IPv6 packet is chosen by its version nibble and read by `Surl.TunnelIp`'s `Ipv6PacketReader`: malformed, with any
extension header, or from another source it is dropped. UDP (checksum required, RFC 8200 section 8.1) shares the flow table, the 64-flow limit
and the 120 s idle timeout with IPv4 and returns as an IPv6 UDP packet from the destination; ICMPv6 echo to the proxy is answered, and the
errors are `Icmpv6Messages`' (from the proxy address, quoting the packet to 1280 bytes in all): destination unreachable code 1 outside the
scope, for TCP, a 65th flow or a refused destination, code 3 for an unreachable one, code 4 for UDP to the proxy; time exceeded for hop limit 0 or
1; parameter problem code 1 pointing at byte 6 for another next header (RFC 8200 section 4). ICMPv6 to another address and every packet to a
multicast address are dropped without an answer (RFC 4443 section 2.4 (e.3)). The datagrams are the same ones `MasqueFaultingTunnelStream` asks
the fault plan about, so a `receive` or `send` rule applies to IPv6 as to IPv4.

The server a composition registers (BL-2850, ADR-0216 decision 1) is `MasqueProtocolServer` (scheme `masque`) with its
certificate record `MasqueServerCertificate`, as `WebTransportProtocolServer` and its certificate are for WebTransport. It
takes the authentication policy, a `Func<MasqueServerCertificate?>` (`null` serves no flow), the `IUdpOriginConnector` and
QUIC's idle timeout; `ServeAsync` runs one `QuicDatagramFlowServer` per flow with `MaxDatagramFrameSize` 65535 and the
head timeout as the handshake limit, serving the templates under the listen URL's path. It refuses a flow past a limit
(`WriteRefusalAsync`), closes a cut flow gracefully and withholds `Proxy-Authorization` and the other
`HttpWithheldHeaderNames` from the decrypted-bytes notes. Registering it in `Surl.Composition`, its default port, the
`--aihelp` topic and `SURL_EXTENSIONS=0` are BL-2690's.
What is here (BL-2688, CONNECT-UDP):

- `MasqueApplicationProtocol` - the public `IQuicApplicationProtocol` for one QUIC connection: an `Http3ConnectionServer`
  with the `connect-udp` handler and `MasqueRequestStreamHandler` for every other request. The composing server (BL-2690)
  sets `Surl.Quic`'s `MaxDatagramFrameSize` to `MasqueApplicationProtocol.MaxDatagramFrameSize` (65535). A client that
  takes or sends no QUIC DATAGRAM is served over `DATAGRAM` capsules.
- `MasqueRequestJudge` - ADR-0216 decision 3's order: (1) `:scheme` other than `https` or no `:authority` is `400`;
  (2) the login (`MasqueProxyAuthentication`: `Proxy-Authorization` read as `Authorization`, `407` with `proxy-authenticate`,
  `403` for a refusal, NTLM and Negotiate never judged or offered); (3) `404` for a path outside both templates, `400` for a
  malformed variable (or the `ip` template on `connect-udp`), `405` with `allow: CONNECT` for another method. Then the handler
  asks the seam: `403`, `502` or `504` by `OriginConnectionFailure`. Steps 3 and 5 carry `proxy-status: surl; error=<type>`
  (`MasqueProxyStatus`); no refusal has a body. Step 4, the fault plan, is `MasqueConnectFaults` and `MasqueFaultingTunnelStream` (BL-2796).
- `MasqueUriTemplates` - RFC 9298 section 2's template under the listen path, variables percent-decoded once.
- `MasqueConnectUdpHandler` - answers `200` with `capsule-protocol: ?1`, relays with a `MasqueUdpTunnel`, ends the stream with
  FIN, and publishes `MasqueTunnelEvent` `refused` (no flow opened), `opened` (after the `200`) and `closed` (with the counters).
- `MasqueUdpTunnel` - context-ID-0 payloads both ways; any other context ID, a cut-short one or a payload past 65507 bytes is
  dropped, other capsules are ignored; a reply goes as a QUIC DATAGRAM or, when the client takes none or it does not fit, as a
  `DATAGRAM` capsule (`Http3ExtendedConnectSession.SendHttpDatagramAsync`), and is dropped when it fits neither. The tunnel ends
  when the request stream ends, the flow has been idle for 120 s on the injected `TimeProvider`, the flow ends or fails (noted in
  the log), or the connection is cancelled. `IMasqueTunnelStream` is the seam the tunnel's own tests drive without QUIC.

`Surl.Extended.Protocol.Masque.UnitTests` drives the server over `Surl.Http3.UnitTests`' in-memory HTTP/3 test client, compiled in
by link, with `UnitTestMasque` writing the client's side. Its QUIC runs on the system clock and the server's `ExchangeContext` on a
`ManualTimeProvider`, so moving the clock by 120 s never touches QUIC's own timers.

Faults (BL-2796, ADR-0216 decision 6 item 4), scheme `masque`, both tunnels. `MasqueConnectFaults` asks the plan once per
`CONNECT` after the login and path checks and before the seam: a `refuse-login` rule at the login point (account scoped) answers
`407`; at the command point (`stage=command`, command `CONNECT`, path the request's path) `error` answers its status 400-599 and
optional text (a body only when text is given), `delay` holds the answer on the injected clock, `drop` resets the request stream
`H3_REQUEST_REJECTED`; any other kind or an unusable reply is noted and the request is served as usual. A refused CONNECT is a
`MasqueTunnelEvent` `refused`. `MasqueFaultingTunnelStream` wraps the session's stream and asks the plan at each HTTP Datagram
(also a `DATAGRAM` capsule) with command `receive` (from the client) or `send` (to the client): `delay` holds it, `drop`
discards it, each publishing `FaultAppliedEvent`. So ADR-0216's `mode=connect` is `command=CONNECT` and a datagram rule is
`command=receive` or `command=send`; `every=` is not a fault key, only `times=` is. Rules need `stage=command` (the default
stage of delay and drop, `accept`, is the engine's).

Listen URLs inside the tunnel (BL-2800, ADR-0216 decision 5): `MasqueTunnelListeners` is the `IListenerFactory` the composition starts a listen
URL with when its host is a proxy address (`IsTunnelHost`; `--masque-address`, and the IPv6 one when the tunnel carries IPv6); every other
listen URL goes through the socket factory. Unlike the WireGuard peer's `TunnelListenerFactory` (one tunnel, one endpoint) the instance has a
tunnel per CONNECT-IP session, so a bound port is a queue (`BoundPort`) that every open session's `MasqueTunnelSession` feeds: a session owns one
`Surl.TunnelIp` `TunnelEndpoint` per proxy address, listens on every port already bound when it opens and on each port bound later, and a
session that ends resets its connections. A TCP packet to a proxy address that some listen URL serves goes to the session's endpoint (a SYN to a
port nobody serves gets a RST); with no listen URL bound there, TCP is refused with ICMP code 13 as before. The endpoint's packets leave through one
queue and one loop, so segments keep their order. Port 0 takes the lowest free port from 49152; TLS upgrades go through the optional
`ITlsStreamUpgrader`; the MTU is 1280. Datagram listen URLs (BL-2882) bind UDP ports on the proxy address, a port space apart from TCP (port 0 also
from 49152): `StartDatagramListenerAsync` gives an `IDatagramListener` (`MasqueTunnelDatagramListener`) over a `BoundDatagramPort`, a queue of
flows every session's `TunnelEndpoint.ListenUdp` feeds, one flow per inner address and port, whose replies leave through the same ordered send
loop as TCP segments. UDP to a proxy address some datagram listen URL serves goes to the session's endpoint, which answers an unbound port with
ICMP or ICMPv6 port unreachable; with none bound the tunnel answers it as before. A session that ends ends its flows. `MasqueProtocolServer` and `MasqueApplicationProtocol` take the optional
`MasqueIpSettings` and `MasqueTunnelListeners` (built from the same settings); `Surl.Composition`'s `MasqueTunnelComposition` builds both from `--masque-address` and `--masque-client-address` (BL-2883) and its `TunnelRoutingListenerFactory` starts a listen URL whose host is the proxy address through `MasqueTunnelListeners` and every other through the socket factory; the instance's one HTTP server (and so its stores) serves both.