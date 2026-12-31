# Surl.Extended.Protocol.Masque.UnitLibrary

The MASQUE proxy of [ADR-0216](../../../Documentation/Planning/Decisions/ADR-0216-the-masque-proxy.md), served over HTTP/3 on
UDP and over an HTTP/1.1 `Upgrade` on TCP and TLS, on the one port of a `masque://` listen URL. It relays CONNECT-UDP
(RFC 9298) and CONNECT-IP (RFC 9484), judged by those RFCs and RFC 9297, RFC 9220, RFC 9221 and RFC 9209, never by upstream
curl (which has no MASQUE option) or the Curl port. `SURL_EXTENSIONS=0` turns it off. The rules a change here must keep are in
[CLAUDE.md](CLAUDE.md).

## The two servers

| Server | Transport | Serves |
| --- | --- | --- |
| `MasqueHttp3ProtocolServer` (scheme `masque`) | UDP, one QUIC connection per flow, `h3` | extended `CONNECT` with `:protocol` `connect-udp` or `connect-ip`; HTTP Datagrams as QUIC DATAGRAMs, or as `DATAGRAM` capsules when the client takes none or the payload does not fit |
| `MasqueUpgradeProtocolServer` (scheme `masque`) | TCP, TLS from the first byte (`masque` is one of `TlsSchemes`) | one `GET` with `Connection: Upgrade` and `Upgrade: connect-udp` or `connect-ip` per connection, answered `101 Switching Protocols`; every HTTP Datagram is a `DATAGRAM` capsule |

Both judge a request with `MasqueRequestJudge` and run the same tunnels, `MasqueUdpTunnel` and `MasqueIpTunnel`, over an
`IMasqueTunnelStream`: `Http3MasqueTunnelStream` over an `Http3ExtendedConnectSession`, `Http1MasqueTunnelStream` over the
upgraded connection (`MasqueUpgradeExchange` reads the request, judges it, asks the fault plan and writes the `101`). Both
publish the same `MasqueTunnelEvent`s. The Upgrade request may use origin-form or absolute-form (RFC 9112 section 3.2.2); its
authority is the absolute-form target's, else `Host`. A request that is not an upgrade to one of the two protocols is answered
`405` after the login, with `allow: GET`.

## The judgement order

`MasqueRequestJudge` follows ADR-0216 decision 3: (1) a `:scheme` other than `https` or no authority is `400`; (2) the login
(`MasqueProxyAuthentication` reads `Proxy-Authorization` as `Authorization`; `407` with `proxy-authenticate` for a missing
or wrong login, `403` only when the policy forbids with no challenge to offer; NTLM and Negotiate are never judged or offered); the login is judged with the exchange's token, so closing the connection
does not cut a refusal's delay short, and a request of an ended connection goes no further (BL-3127); (3) `404` for a path outside both templates, `400` for a malformed
variable or the `ip` template on `connect-udp`, `405` for another method (`allow: CONNECT` on HTTP/3); then (4) the fault plan,
then (5) the flow through `IUdpOriginConnector`, whose failure is `403`, `502` or `504`. Steps 3 and 5 carry
`proxy-status: surl; error=<type>` (`MasqueProxyStatus`), and no refusal has a body unless a fault rule chose text.
`MasqueUriTemplates` serves RFC 9298 section 2's template and RFC 9484's under the listen URL's path, variables percent-decoded
once. The library constructs no socket: the outbound UDP flow comes from `IUdpOriginConnector`, which applies the allowed-target
rule.

## CONNECT-UDP

`MasqueConnectUdpHandler` answers `200` with `capsule-protocol: ?1`, relays with a `MasqueUdpTunnel` and publishes
`MasqueTunnelEvent` `refused` (no flow opened), `opened` (after the `200` or `101`) and `closed` (with the counters).
`MasqueUdpTunnel` relays context ID 0 payloads both ways; any other context ID, a cut-short payload or one past 65507 bytes is
dropped, other capsules are ignored. A reply goes as a QUIC DATAGRAM or, when the client takes none or it does not fit, as a
`DATAGRAM` capsule, and is dropped when it fits neither. The tunnel ends when the request stream or connection ends, the flow has
been idle for 120 s on the injected `TimeProvider`, the flow ends or fails (noted in the log), or the exchange is cancelled.

## CONNECT-IP

`MasqueConnectIpHandler` and `MasqueIpTunnel`. After the `200` or `101` the tunnel writes `ADDRESS_ASSIGN`
(`MasqueIpSettings.ClientAddress`, default `10.78.0.2`, prefix 32) and `ROUTE_ADVERTISEMENT` (`MasqueIpScope`: the allowed ranges
narrowed to the request's `target` and `ipproto`). The routes are `MasqueIpSettings.AllowedRanges`, which `Surl.Composition`
derives from loopback and each `--proxy-allow-origin`. A `target` that is an IPv6 literal is refused (`502`) unless the tunnel
carries IPv6, and a DNS name is refused (`502`) because the tunnel has no resolver.

- An `ADDRESS_REQUEST` is answered per request ID: the first IPv4 request for no address or the assigned one is granted, every
  other gets `0.0.0.0/32` or `::/128` (RFC 9484 section 4.7.2). A malformed one, or one with no address, aborts the tunnel: the
  HTTP/3 request stream is reset `H3_MESSAGE_ERROR`, and the Upgrade connection is aborted.
- IPv4 packets (context ID 0): UDP is relayed through `IUdpOriginConnector`, one flow per (source port, destination, destination
  port), at most 64, idle 120 s; an echo to `MasqueIpSettings.TunnelAddress` (`10.78.0.1`) is answered; ICMP to another address,
  malformed packets, fragments and a wrong source are dropped; the rest get ICMP destination unreachable (13 outside the scope, for
  a refused destination, a 65th flow or TCP; 2 for another protocol; 3 for UDP to the proxy; 1 for an unreachable one) or time
  exceeded (TTL 0 or 1). The packet codecs are `Surl.TunnelIp`'s; the ICMP error messages are `MasqueIcmpErrors`'.
- IPv6 is on only when `MasqueIpSettings.IsIpv6Enabled`: it has `TunnelAddressV6` and `ClientAddressV6`
  (`MasqueIpSettings.DefaultWithIpv6` is `fd78::1`, `fd78::2` and `::1/128` also allowed; `Default` has none, so an IPv6 packet is
  dropped). Then the first `ADDRESS_ASSIGN` carries both addresses (request ID 0, prefix 32 and 128), `ROUTE_ADVERTISEMENT` lists
  the IPv4 ranges then the IPv6 ones (an IPv6 `target` narrows only the IPv6 side, an IPv4 one only the IPv4 side), and one
  `ADDRESS_REQUEST` of each version is granted when it asks for no address or the assigned one. An IPv6 packet is chosen by its
  version nibble and read by `Surl.TunnelIp`'s `Ipv6PacketReader`; malformed, with any extension header, or from another source it
  is dropped. UDP (checksum required, RFC 8200 section 8.1) shares the flow table, the 64-flow limit and the 120 s idle timeout
  with IPv4. ICMPv6 echo to the proxy is answered, and the errors are `Icmpv6Messages`' (from the tunnel address, quoting the packet
  to 1280 bytes in all): destination unreachable code 1 outside the scope, for TCP, a 65th flow or a refused destination, code 3
  for an unreachable one, code 4 for UDP to the proxy; time exceeded for hop limit 0 or 1; parameter problem code 1 pointing at
  byte 6 for another next header (RFC 8200 section 4). ICMPv6 to another address and every packet to a multicast address are
  dropped without an answer (RFC 4443 section 2.4 (e.3)).

### Listen URLs inside the tunnel

`MasqueTunnelListeners` is the `IListenerFactory` the composition starts a listen URL with when its host is a tunnel address
(`IsTunnelHost`; `--masque-address`, and the IPv6 one when the tunnel carries IPv6); every other listen URL goes through the
socket factory. Unlike the WireGuard peer's `TunnelListenerFactory` (one tunnel, one endpoint) the instance has a tunnel per
CONNECT-IP session, so a bound port is a queue (`BoundPort`) that every open session's `MasqueTunnelSession` feeds: a session owns
one `Surl.TunnelIp` `TunnelEndpoint` per tunnel address, listens on every port already bound when it opens and on each port bound
later, and a session that ends resets its connections. A TCP packet to a tunnel address that some listen URL serves goes to the
session's endpoint (a SYN to a port nobody serves gets a RST); with no listen URL bound there, TCP is refused with ICMP code 13.
The endpoint's packets leave through one queue and one loop, so segments keep their order. Port 0 takes the lowest free port from
49152; TLS upgrades go through the optional `ITlsStreamUpgrader`; the MTU is 1280.

Datagram listen URLs bind UDP ports on the tunnel address, a port space apart from TCP (port 0 also from 49152):
`StartDatagramListenerAsync` gives an `IDatagramListener` (`MasqueTunnelDatagramListener`) over a `BoundDatagramPort`, a queue of
flows every session's `TunnelEndpoint.ListenUdp` feeds, one flow per inner address and port, whose replies leave through the
same ordered send loop as TCP segments. UDP to a tunnel address some datagram listen URL serves goes to the session's endpoint,
which answers an unbound port with ICMP or ICMPv6 port unreachable; with none bound the tunnel answers it as above.

## The server a composition registers

`MasqueHttp3ProtocolServer` has its certificate record `MasqueServerCertificate`, as `WebTransportProtocolServer` has for
WebTransport. It takes the authentication policy, a `Func<MasqueServerCertificate?>` (`null` serves no flow), the
`IUdpOriginConnector` and QUIC's idle timeout. `ServeAsync` runs one `QuicDatagramFlowServer` per flow with `MaxDatagramFrameSize`
65535 and the head timeout as the handshake limit, serving the templates under the listen URL's path. It refuses a flow past a
limit (`WriteRefusalAsync`), closes a cut flow gracefully and withholds `Proxy-Authorization` and the other
`HttpWithheldHeaderNames` from the decrypted-bytes notes. `MasqueApplicationProtocol` is the `IQuicApplicationProtocol` for one
QUIC connection: an `Http3ConnectionServer` with the `connect-udp` and `connect-ip` handlers and `MasqueRequestStreamHandler` for
every other request. `MasqueUpgradeProtocolServer` takes the same policy and connector and the optional `MasqueIpSettings` and
`MasqueTunnelListeners`, and withholds the same fields with an `HttpRequestHeadBytesRedactor`.
`MasqueTunnelComposition` in `Surl.Composition` builds the settings and listeners from `--masque-address` and
`--masque-client-address`.

## Tests

`Surl.Extended.Protocol.Masque.UnitTests` drives the HTTP/3 path over `Surl.Http3.UnitTests`' in-memory HTTP/3 test client,
compiled in by link, with `UnitTestMasque` writing the client's side. Its QUIC runs on the system clock and the server's
`ExchangeContext` on a `ManualTimeProvider`, so moving the clock by 120 s never touches QUIC's own timers.
`IMasqueTunnelStream` is the seam the tunnels' own tests drive without QUIC or a connection.
