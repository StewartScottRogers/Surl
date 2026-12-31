# Surl.Extended.Protocol.Masque.UnitLibrary

An extended server (ADR-0083, ADR-0210 kind C): the MASQUE proxy of ADR-0216, over HTTP/3 on UDP (`MasqueHttp3ProtocolServer`) and
over an HTTP/1.1 `Upgrade` on TCP and TLS (`MasqueUpgradeProtocolServer`, ADR-0216 amendment 1), both on the one port of a
`masque://` listen URL. Upstream curl has no MASQUE option, so it is judged by RFC 9298 (CONNECT-UDP), RFC 9484 (CONNECT-IP),
RFC 9297 (HTTP Datagrams and the Capsule Protocol), RFC 9220 (extended CONNECT), RFC 9221 (QUIC DATAGRAM) and RFC 9209
(`Proxy-Status`), never by the Curl port, and its unit tests replay bytes written from those specifications.
`SURL_EXTENSIONS=0` turns it off. What each part does is in [README.md](README.md); keep it true when you change code here.

## References

The csproj holds five project references: `Surl.Protocol.Abstractions`, `Surl.Http3`, `Surl.HttpMessage` (reads and redacts the
Upgrade request head), `Surl.Quic` and `Surl.TunnelIp` (packet codecs for CONNECT-IP). `ProtocolIsolationTests` allows exactly
those five and no other protocol server. The library constructs no socket: the outbound UDP flow comes from
`IUdpOriginConnector`, which also applies the allowed-target rule.

## One set of tunnels, two transports

- `MasqueUdpTunnel` and `MasqueIpTunnel` run over `IMasqueTunnelStream`. `Http3MasqueTunnelStream` wraps an
  `Http3ExtendedConnectSession`; `Http1MasqueTunnelStream` reads and writes capsules on an upgraded connection, where every HTTP
  Datagram is a `DATAGRAM` capsule. Neither tunnel knows which transport it is on, so a rule added to a tunnel holds on both.
- `MasqueRequestJudge` judges both transports in ADR-0216 decision 3's order. `MasqueUpgradeExchange` maps an Upgrade request
  to an extended `CONNECT` on `https` before judging it, so the statuses and `proxy-status` values are the same; only `allow`
  differs (`GET` on the Upgrade path).
- Every outcome is a `MasqueTunnelEvent` (`refused`, `opened`, `closed`) on both transports.
- `MasqueUpgradeProtocolServer` implements `IExchangeBytesRedactingServer`; `Proxy-Authorization` stays out of the
  decrypted-bytes notes on both.

## Faults (ADR-0216 decision 6 item 4)

Scheme `masque`, both tunnels and both transports. `MasqueConnectFaults` asks the plan once per request after the login and path
checks and before the seam. A `refuse-login` rule at the login point (account scoped) answers `407`. At the command point
(`stage=command`, `command=CONNECT`, path the request's path) `error` answers its status 400-599 with a body only when text is
given, and `delay` holds the answer on the injected clock; on HTTP/3 the client abandoning the request stream ends that hold, with nothing answered and no tunnel event (BL-3134); on the Upgrade path the client closing or resetting the connection ends it the same way (BL-3165). `drop` differs by transport: on HTTP/3 it resets the request stream
`H3_REQUEST_REJECTED`; on the Upgrade path (a `GET`, not a `CONNECT`, but matched with the same `command=CONNECT`) it aborts the
connection and writes no answer. Any other kind or an unusable reply is noted and the request is served as usual. A faulted
request is a `MasqueTunnelEvent` `refused`.

`MasqueFaultingTunnelStream` wraps either stream and asks the plan at each HTTP Datagram (also a `DATAGRAM` capsule) with
`command=receive` (from the client) or `command=send` (to the client): `delay` holds it, `drop` discards it, each publishing
`FaultAppliedEvent`. A datagram's hold ends with its tunnel and, on HTTP/3, when the client abandons the request stream, which
ends the tunnel (BL-3140). On the Upgrade path a hold also ends when the client closes or resets the connection (BL-3165, BL-3208): `MasqueClientDepartureWatch` watches it only while no capsule read is waiting on it, since that read notices a departure itself. `every=` is not a fault key, only `times=` is. Rules need `stage=command` (the default stage of delay and
drop, `accept`, is the engine's).

## Tests

`Surl.Extended.Protocol.Masque.UnitTests` drives the HTTP/3 path over `Surl.Http3.UnitTests`' in-memory HTTP/3 test client,
compiled in by link, with `UnitTestMasque` writing the client's side; its QUIC runs on the system clock and the server's
`ExchangeContext` on a `ManualTimeProvider`.
