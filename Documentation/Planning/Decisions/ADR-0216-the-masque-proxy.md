# ADR-0216 — The MASQUE proxy: CONNECT-UDP and CONNECT-IP over HTTP/3 and an HTTP/1.1 Upgrade, and the outbound UDP seam behind them

- **Status:** Accepted. Decisions 1 to 9 describe the HTTP/3 path on UDP; Amendment 1 adds the HTTP/1.1 Upgrade on TCP and TLS, and Amendment 2 corrects passages that outlived the work they described.
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2684, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind C, the oracle,
  `SURL_EXTENSIONS`, the three hosts, the five stand-in answers),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md) (the extended servers),
  [ADR-0117](ADR-0117-how-the-webtransport-server-answers-webtransport.md) (the model: an extended CONNECT server on `Surl.Http3`),
  [ADR-0088](ADR-0088-how-surl-serves-the-http-connect-proxy-and-the-https-proxy.md) (the proxy's login and `--proxy-allow-origin`),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3,
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md), [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md)
  (a new event kind), [ADR-0004](ADR-0004-the-listener-seam-and-the-exchange-context.md) (the listener seam),
  [ADR-0219](ADR-0219-the-wireguard-peer.md) (`Surl.TunnelIp`, which CONNECT-IP reuses).
- **Amends:** ADR-0002 decision 3 (no new horizontal library; the server's references are recorded, see decision 1).
- **Acted on by:** BL-2685 to BL-2690 and the seven tasks this ADR files (decision 9).
- **Oracle:** the specifications, kind C under ADR-0210:
  - RFC 9298 (CONNECT-UDP: section 2 the URI template, sections 3.4 and 3.5 the request and response, section 4 context IDs,
    section 5 the HTTP Datagram payload, context ID 0 and the 65527-byte limit, with unknown context IDs dropped or buffered);
  - RFC 9484 (CONNECT-IP: section 3 the URI template, 4.7 the capsules `ADDRESS_ASSIGN` (4.7.1), `ADDRESS_REQUEST` (4.7.2),
    `ROUTE_ADVERTISEMENT` (4.7.3), section 5 context IDs, and section 6 IP packets in HTTP Datagrams); section numbers checked
    against the RFC texts on 2026-12-11 in BL-2687;
  - RFC 9297 (HTTP Datagrams and the Capsule Protocol), RFC 9220 and RFC 9114 (extended CONNECT on HTTP/3), RFC 9221 (QUIC DATAGRAM);
  - RFC 9209 (`Proxy-Status`), and for the packets RFC 791, RFC 792, RFC 768 and RFC 1071.

  Pinned upstream curl 8.21.0 (`UpstreamCurlBuilds.json`) has `--proxy-http3`, which is HTTP/3 to an HTTPS proxy for an ordinary
  `CONNECT` tunnel, and its static build lists no `proxy-HTTP3` feature; ADR-0210's reading of `--help all` on 2026-12-11 found no
  MASQUE option. So upstream curl cannot send CONNECT-UDP or CONNECT-IP, there is no upstream run, and this ADR pins no byte
  `surl` sends that upstream curl would send. The Curl port is not evidence; it may be an `Integration` client (decision 8).

## Context

The report asks for a MASQUE proxy so an HTTP/3 client can reach a `surl` HTTP/3 server through it: CONNECT-UDP (RFC 9298)
relays one UDP flow per request, and CONNECT-IP (RFC 9484) relays IP packets. Both ride HTTP Datagrams (RFC 9297) on an HTTP/3
extended CONNECT stream. Three gaps stand between that and `surl` today:

1. **Outbound UDP.** `IOriginConnector` is TCP only, and protocol servers never construct a `UdpClient` (root `CLAUDE.md`).
2. **HTTP datagrams on `Surl.Http3`.** Read on 2026-12-11: `IHttp3ExtendedConnectHandler` and `Http3ExtendedConnectSession`
   already read and write capsules, send and receive HTTP datagrams by quarter stream ID (128 held, oldest dropped), hold
   datagrams that arrive before their `CONNECT`, and send `SETTINGS_ENABLE_CONNECT_PROTOCOL` and `SETTINGS_H3_DATAGRAM` whenever a
   handler is registered. WebTransport uses all of it. Little is missing (decision 2).
3. **IP packets.** `Surl.TunnelIp` (ADR-0219) holds IPv4, ICMP and UDP packet codecs and a passive TCP, built by BL-2708
   to BL-2711.

The proxy is a stand-in as well as a server: a test starts it on port 0 in front of a second instance's HTTP/3 or CoAP or DNS
server, asserts on the event stream, and injects delay or loss into the datagrams.

## Decision

### 1. Placement and libraries (kind C, ADR-0210 decision 3)

One new library, a protocol server, no horizontal one:

| Library | Folder | Holds | References |
| --- | --- | --- | --- |
| `Surl.Extended.Protocol.Masque.UnitLibrary` | `Protocols/Proxy/` | the two handlers, the URI templates, the login, the datagram relay, CONNECT-IP's capsules and packet handling | `Surl.Protocol.Abstractions`, `Surl.Http3`, `Surl.Quic` (`QuicVariableLengthInteger`, `IQuicApplicationProtocol`), `Surl.TunnelIp` (packet codecs, BL-2689) |

Two additions go into existing libraries and add no project: the outbound UDP seam in `Surl.Protocol.Abstractions` (decision 4) and
its socket implementation in `Surl.Networking`. Because no library joins ADR-0002 decision 3's table, its table is not amended;
ADR-0002 gains an "Amended" line recording that a protocol server in `Protocols/Proxy/` references `Surl.Http3`, `Surl.Quic` and
`Surl.TunnelIp`, and `ProtocolIsolationTests` allows exactly those three (as it allows them for WebTransport). The server
references no other protocol server; only `Surl.Composition` references it. `Surl.TunnelIp` is in `Protocols/Proxy/` as ADR-0219
decision 1 placed it; the MASQUE server uses its packet codecs and, in BL-2800, its TCP endpoint, never its WireGuard half.

### 2. What `Surl.Http3` needs (BL-2687)

What exists is general enough, so BL-2687 shrinks to three things: a test that a handler registered for `connect-udp` and one for
`connect-ip` get the datagrams and capsules of their own session only; a `SendHttpDatagramAsync` on `Http3ExtendedConnectSession`
that sends a QUIC DATAGRAM when the client sent `SETTINGS_H3_DATAGRAM` = 1 and the payload fits the client's
`max_datagram_frame_size`, and otherwise writes a `DATAGRAM` capsule (type 0x00) on the request stream, which RFC 9297 section 3.5
allows (an intermediary forwarding a received QUIC DATAGRAM SHOULD drop it rather than re-encode it, a rule for forwarding that
this origin-side send does not break) and RFC 9298 section 3 expects, since its tunnels use the Capsule Protocol; and a check that WebTransport's tests still pass. Unlike
WebTransport (which closes a client that takes no datagrams), the proxy never requires them: a client with `max_datagram_frame_size`
0 is served over capsules. A datagram or capsule that does not fit is dropped, as RFC 9298 says.

### 3. The listen scheme, templates, login, targets

- **Scheme and port.** `masque`, default port 443 (the HTTPS convention, as `webtransport`; the `ExtendedSchemeDefaultPorts` row's
  source column names RFC 9298 section 2, as ADR-0083 decision 7 requires): `masque://0.0.0.0:443/`. An extended server, off with
  `SURL_EXTENSIONS=0` (the scheme is `UnsupportedProtocol` (1) and the options below are refused as unknown, exit 2, naming no
  switch). QUIC needs TLS, so the listen URL requires `--cert` and `--key`, refused without as `webtransport` is, and
  `Surl.Quic`'s `MaxDatagramFrameSize` is 65535 as WebTransport sets it.
- **Templates.** RFC 9298 section 2's and RFC 9484 section 3's own defaults, served at the root of the listen URL's path (a listen
  path `/p/` puts them under `/p/`, a prefix and nothing more):
  - `/.well-known/masque/udp/{target_host}/{target_port}/` for `:protocol` `connect-udp`;
  - `/.well-known/masque/ip/{target}/{ipproto}/` for `:protocol` `connect-ip`.

  Variables are percent-decoded once (an IPv6 literal's colons arrive as `%3A`, section 2). `target_host` is a DNS name, an IPv4 or
  an IPv6 literal; `target_port` is 1 to 65535. For CONNECT-IP `target` is `*`, an IP literal or a DNS name and `ipproto` is `*` or
  a number 0 to 255; they scope the routes advertised and the packets accepted (decision 5). The query is ignored.
- **Judgement order, the answers.** The order lets an unauthenticated peer learn as little as possible (NFR-019), as WebTransport's
  does: (1) a `:scheme` other than `https` or no `:authority`, `400`; (2) the login (below), `407`; (3) a path outside both
  templates, `404`; a path inside one with a variable that does not parse (empty, a port outside 1 to 65535, a bad percent escape,
  a `connect-udp` request on the `ip` path or the reverse), `400`; a method other than `CONNECT` on a path of the templates, `405`
  with `allow: CONNECT`; (4) the fault plan (decision 6); (5) opening the flow through the seam (decision 4), whose failure
  gives `403` for a destination the allowed-target rule refuses, `502` for a name that does not resolve or a destination
  unreachable, `504` for a timeout; (6) `200` with `capsule-protocol: ?1`, the stream kept open. Every `4xx` and `5xx` from steps
  (3) and (5) carries `proxy-status: surl; error=<type>` (RFC 9209 section 2) with the types `http_request_error`,
  `destination_not_found`, `dns_error`, `destination_ip_prohibited`, `destination_ip_unroutable` and `connection_timeout` as the
  failure gives it, and no body: the response never carries an exception message, a resolved address or the version
  (NFR-019, ADR-0207).
- **The login.** `Proxy-Authorization`, judged by the same `IAuthenticationPolicy` the HTTP proxy is composed with (`-U`/`--proxy-user`
  and `--proxy-user-file`), reading `Proxy-Authorization` as `Authorization` as `ProxyFieldRules.ProxyLoginFields` does and the
  `CONNECT`'s authority-form target as the Digest `uri`. A challenge is `407` with one `proxy-authenticate` per value, and
  `Forbidden` is `403`. A wrong login is a challenge, so it is `407` as a missing one is;
  `Forbidden` is left for a request no challenge can be offered to. There is no HTTP/2 form: the TCP port of Amendment 1
  agrees no ALPN protocol (stated 2026-12-24, BL-2989). A request stream is a whole exchange, so only mechanisms that finish on one stream are offered
  (Basic, Digest, Bearer; the policy's connection-bound ones, NTLM and Negotiate, are left out of the challenge, as `WebTransportConnectAuthentication`
  leaves them). Each judgement is a `LoginJudgedEvent` with scheme `masque`. With no account composed there is no login.
- **Allowed targets: loopback unless listed.** The proxy relays to loopback addresses only, widened by `--proxy-allow-origin
  <address[/prefix]>` and `--proxy-allow-origin '*'` (a loosening that warns, as it does for the HTTP proxy and SOCKS), whose
  parsed ranges `Surl.Composition` already hands to `AllowedOriginRule`; a `masque://` listen URL is added to the listen URLs that accept the option
  (BL-2690, BL-2797). The rule is applied by the socket connector after resolution, so a name that resolves outside the allowed
  ranges is refused (rebinding resistance), and a proxy refuses its own bound end point (ADR-0088 amendment 11) so a client cannot loop the
  proxy into itself. Nothing but the allowed-target rule widens what a peer may do, and nothing widens by default.

### 4. The outbound UDP seam (BL-2685, BL-2686)

**Decision: a connected-flow interface in `Surl.Protocol.Abstractions`, a socket implementation in `Surl.Networking`, an in-memory fake for tests.**
The proxy constructs no `UdpClient`.

```csharp
public interface IUdpOriginConnector
{
    ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);
}
public interface IUdpOriginFlow : IAsyncDisposable
{
    ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken);
    ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken); // datagram length, 0 allowed; -1 once disposed
}
```

- `ConnectAsync` fails with the existing `OriginConnectionException` and `OriginConnectionFailure` (`HostNotFound`, `NotAllowed`,
  `Unreachable`, `TimedOut`; `Refused` is never used for UDP). One failure type is shared with `IOriginConnector`, so the
  proxy's mapping (decision 3) is one switch.
- A flow is *connected*: it sends to one destination and delivers datagrams from that destination only, which is what RFC 9298 asks of the proxy's UDP socket. `SendAsync` after disposal is `ObjectDisposedException`; cancellation and disposal end
  a pending receive (`OperationCanceledException`, `-1`).
- `SocketUdpOriginConnector` (BL-2686) is the only place a UDP socket is made for it. It resolves, applies the same
  `AllowedOriginRule` object the TCP connector holds (one rule per instance, so the two cannot disagree), and refuses a
  destination that is one of the instance's own bound end points. It is on `ComposedProtocolServices` beside `OriginConnector`.
- `InMemoryUdpOriginConnector` records the datagrams each flow sent, delivers datagrams a test queues, can be told to refuse a
  destination (with a chosen `OriginConnectionFailure`) and ends a receive on cancellation, as `InMemoryOriginConnector` does for TCP.

**How a datagram reaches `surl`'s own UDP listeners (`dns`, `tftp`, `coap`, and a second instance's `http3`):** by real UDP over
loopback. The proxy opens a flow to `127.0.0.1` and the listener's bound port (the test learns it from the listener's `BoundPort`, as
for any port 0 listener) and the kernel delivers it, exactly as a client's would arrive. There is no in-process shortcut because a
shortcut would test a path no real client takes, and because every datagram server already receives its transport from the
listener seam (ADR-0004). It stays inside the loopback rule, so it needs no option. Tests of the proxy alone use the in-memory
fake and need no network.

### 5. CONNECT-IP's scope for a stand-in (BL-2689, BL-2799, BL-2800)

A stand-in has no reason to be a router, and `surl` cannot send raw IP packets without a raw socket (administrator rights, no port 0,
no determinism). So CONNECT-IP is **a UDP and ICMP-echo gateway plus, later, the instance's own TCP servers**, and says so
in everything else:

- **Setup.** After `200` the proxy sends `ADDRESS_ASSIGN` (type 0x01) with the client address (`--masque-client-address`, default
  `10.78.0.2`, one address, no prefix beyond /32) and `ROUTE_ADVERTISEMENT` (0x03) listing the ranges the allowed-target rule
  admits (loopback `127.0.0.0/8`, each `--proxy-allow-origin` range, or all of `0.0.0.0/0` for `*`), intersected with the request's
  `target` and `ipproto`. The proxy's own address (`--masque-address`, default `10.78.0.1`) answers ICMP echo. An
  `ADDRESS_REQUEST` (0x02) is answered with the configured address: BL-2689 reads RFC 9484 section 4.7 for what a request the proxy
  cannot grant must get and, if the RFC says to end the stream, does, and says which in Notes.
- **IPv6 (BL-2799, built).** When `MasqueIpSettings` holds an IPv6 proxy and client address the tunnel also carries IPv6, the packet's version nibble choosing the reader (RFC 8200). `ADDRESS_ASSIGN` then holds both addresses (IPv6 prefix 128), `ROUTE_ADVERTISEMENT` the IPv4 ranges then the IPv6 ones (RFC 9484 section 4.7.3), and `ADDRESS_REQUEST` is granted once per IP version. UDP over IPv6 needs its checksum (RFC 8200 section 8.1) and shares the flow table and its limits. The answers are ICMPv6 (RFC 4443) from the tunnel address: destination unreachable code 1 where IPv4 uses code 13 (and for TCP), code 3 where IPv4 uses host unreachable, code 4 for UDP to the proxy; time exceeded for hop limit 0 or 1; parameter problem code 1 pointing at the Next Header field for another protocol (RFC 8200 section 4), where IPv4 uses protocol unreachable; none for a multicast destination (RFC 4443 section 2.4 (e.3)). A packet with an extension header is dropped. The default settings carry no IPv6, so today's behaviour holds until BL-2797's options set the addresses. Decided by Claude under Stewart's delegation.
- **Packets** are HTTP Datagram payloads with context ID 0 (section 6), IPv4 first; IPv6 as built by BL-2799 (below). A packet is dropped silently
  when malformed (version, IHL other than 5, a length or header checksum that does not hold, a fragment, a source other than the
  assigned address). Of the rest:
  - **UDP** (protocol 17, RFC 768) to an address and port the route table admits: relayed through the seam as a payload, one flow
    per (source port, destination address, destination port), at most 64 flows a session, each closed after 120 s idle on the
    `TimeProvider`; the reply returns as an IPv4 UDP packet from the destination to the client with correct checksums (RFC 1071).
    A UDP packet to a destination the rule refuses is answered ICMP destination unreachable, code 13 (administratively
    prohibited), as is one to a 65th flow.
  - **ICMP echo request** (protocol 1, RFC 792) to the tunnel address: an echo reply. To any other address it is dropped, since no
    raw socket exists.
  - **TTL** 0 or 1 on a packet that would be relayed: ICMP time exceeded, code 0, from the tunnel address (RFC 792).
  - **TCP and every other protocol** to a relayed address: ICMP destination unreachable, code 13 (TCP) or code 2 (protocol
    unreachable). An ICMP error is never answered with an ICMP error (RFC 1122).
- **Why this scope.** CONNECT-UDP is the report's use (HTTP/3 and DNS and CoAP are UDP). CONNECT-IP's value to a stand-in is a test
  that sends real IP packets and sees UDP and echo answered and the rest refused loudly, with each decision observable. Forwarding TCP
  to the network would need either raw sockets or a hand-built TCP bridge in the outbound direction; `surl` refuses the first and
  `Surl.TunnelIp`'s TCP is passive. The passive TCP is used the other way round (BL-2800): a listen URL whose host is `--masque-address`
  is served to TCP connections made inside the tunnel, exactly as ADR-0219 decision 5 does for WireGuard, one endpoint per
  session, so a client reaches `surl`'s own `http`, `ftp` or `smtp` servers through the tunnel and sees the same stores as over
  loopback. Reconciling with ADR-0219's "reconciling the two is that ADR's": the packet codecs are `Surl.TunnelIp`'s,
  BL-2689 depends on BL-2708, and nothing in `Surl.TunnelIp` changes for this ADR except that BL-2800 generalises BL-2711's listener factory if it is tied to one peer.

### 6. Stand-in contract (ADR-0210 decision 6)

1. **Store.** None. Tunnels and flows are in memory, never in a snapshot, and `reset` closes every open tunnel (each stream ends with `FIN`).
2. **Events.** No wiring of its own, two kinds:
   - each login judged is a `LoginJudgedEvent` (scheme `masque`);
   - one **new event kind**, `MasqueTunnelEvent(long? ExchangeId, string Kind, string Target, string State, long DatagramsFromClient, long DatagramsToClient, long BytesFromClient, long BytesToClient)`,
     with `Kind` `connect-udp` or `connect-ip`, `Target` the target host and port (or the target and protocol of the template),
     `State` `opened` (after `200`), `refused` (a `CONNECT` answered `4xx` or `5xx`, with the exchange's status in the exchange log, not the event)
     and `closed` (stream end, reset, idle, `reset`, or the instance stopping), the counters at that moment. It holds no payload byte, no login
     and no resolved address (BL-2795, following ADR-0171 and BL-2789). `TunnelSessionEvent` (ADR-0219) was rejected: its `PeerPublicKey`
     names a key MASQUE has none of, and it has no target, which is the field a test asserts.
   Each `CONNECT` is also an exchange in the exchange log, as a WebTransport `CONNECT` is. The Curl port's `Integration` test asserts on
   `MasqueTunnelEvent` only (decision 8).
3. **Seed, reset, snapshot.** Nothing to seed: the assigned addresses are options (decision 7), and there are no keys or tokens.
   Reset closes tunnels; snapshot and restore ignore them.
4. **Faults** (BL-2796), per listener, account or path as ADR-0124 has it, with `scheme=masque`; a rule's `path` matches the `CONNECT`'s path, so one target is faulted alone:
   - `error` answers the `CONNECT` with the rule's status, opening no flow, and `refuse-login` answers `407`;
   - `delay` delays each datagram (a UDP payload or an IP packet) by the given time on the injected clock, in either direction, and `drop` drops each datagram it matches (`times=`, `every=`), which is how a test proves a client handles loss;
   - with `mode=connect` (written `command=CONNECT`, as BL-2796 built it; a datagram rule is `command=receive` or `command=send`, and `every=` is not a fault key), `delay` holds the `CONNECT`'s answer and `drop` resets the request stream `H3_REQUEST_REJECTED`;
   - `out-of-space` does not apply and is refused as a rule for `masque`. No new fault kind.
   The plan is asked once per `CONNECT`, after the login and before the seam, and once per datagram where it is received and where it is sent.
5. **Time and randomness.** Flow idle timeouts, the fault delays and every `HTTP/3` timer read the injected `TimeProvider`. The proxy draws no
   random number, so it needs no seed option and `--random-seed` changes nothing about it.

### 7. The three hosts and `--aihelp`

- `surl`: the listen URL `masque://0.0.0.0:443/` with `--cert` and `--key`, `--proxy-allow-origin` and the login options as above, and
  two new options (BL-2797), both refused (exit 2, `FailedInit`) without a `masque://` listen URL:

  | Option | Meaning |
  | --- | --- |
  | `--masque-client-address <address>` | The address `ADDRESS_ASSIGN` gives, default `10.78.0.2`; an IPv4 address (IPv6 with BL-2799); loopback, unspecified, multicast and link-local refused. |
  | `--masque-address <address>` | The proxy's own address in a CONNECT-IP tunnel, default `10.78.0.1`; the same refusals, and not equal to the client's. |

  Both have `-K` file lines of the same names and are in the `masque` and `security` categories. The `masque` scheme's `HelpCategories`
  row, the `masque` topic (about text with ADR-0083 decision 8's sentence "judged by its specification, not by upstream curl" and
  naming the Curl port's client in prose only, and an example starting the proxy in front of an `http3` listener with no curl line),
  and the `AiHelpTextTests` topic list growing by one are BL-2690's. No new `SurlExitCode` member.
- `Surl.Api`: the listen URL as for any server (a `SurlServerOptions` listen URL `masque://127.0.0.1:0/` with `AreExtensionsTurnedOn = true`
  and the certificate settings WebTransport uses), plus `MasqueAddress` and `MasqueClientAddress` (BL-2797), added never repurposed, a
  misused value an `ArgumentException`. The seam `IUdpOriginConnector` is the `ApiTestSeams` replacement point for an in-memory test.
- `surl-mcp`: `start_server` takes the listen URL and the options through `arguments`; `get_exchanges` shows the `MasqueTunnelEvent` and the
  `LoginJudgedEvent`. No new tool, and no store operation (there is no store).
- A non-.NET suite uses the control endpoint's event stream for the same events.
- `PeerDisclosureCoverageTests` (ADR-0207) gets the server's row: a peer learns no exception text, no resolved address, no account name
  and no version, and every refusal's body is empty (BL-2690).

### 8. The Curl port as an `Integration` client (ADR-0210 decision 2, kind C)

Yes, for the tunnel only: `CurlPortClientRunsHttp3ThroughSurlMasqueTests` in `Surl.Conformance.CurlPort.UnitTests` (BL-2798) is an
`Integration` test that starts `surl` with `masque://` and an HTTP/3 server, runs the pinned Curl port client through the proxy,
and asserts a `MasqueTunnelEvent` `opened` of kind `connect-udp` and a `closed` with `DatagramsFromClient` above 0. It never asserts
the tunnelled HTTP, which an original server's own tests prove, and never what the port prints. It is Inconclusive when the pinned
port build is absent or has no MASQUE option. The port's output is never evidence, an expected value or ADR material.

### 9. What this means for the chain

Each change is logged in the task; tasks filed by this ADR are marked:

- **BL-2685** names the seam of decision 4 (`IUdpOriginConnector`, `IUdpOriginFlow`, `InMemoryUdpOriginConnector`; the failure type is the existing `OriginConnectionException`).
- **BL-2686** names `SocketUdpOriginConnector`, shares the TCP connector's `AllowedOriginRule` and refuses the instance's own end points.
- **BL-2687** shrinks to decision 2 (a test, `SendHttpDatagramAsync`, nothing else), and `SETTINGS_H3_DATAGRAM` is already sent.
- **BL-2688** takes the judgement order, the `Proxy-Status` errors, the login, the datagram-or-capsule reply and the flow idle timeout of decision 3, 4 and 5; its `400` for a path outside the template becomes `404`, `400` for a malformed variable; it also publishes the events (it depends on BL-2795) and adds the `ProtocolIsolationTests` allowance of decision 1.
- **BL-2689** takes decision 5 and depends on BL-2708 for the packet codecs.
- **BL-2690** registers the scheme, port, topic and peer-disclosure row; the options arrive in BL-2797.
- **Filed (seven):** BL-2795 `MasqueTunnelEvent` and its reach; BL-2796 the faults; BL-2797 the two options and the `SurlServerOptions` members; BL-2798 the Curl port's `Integration` test; BL-2799 IPv6 in CONNECT-IP; BL-2800 listen URLs inside the CONNECT-IP tunnel; BL-2801 the `Surl.Api` and `surl-mcp` end-to-end proof.

## Amendment 1 (2026-12-17, BL-2914): the HTTP/1.1 Upgrade on TCP

Decided by Claude under Stewart's delegation.

RFC 9298 section 3.3 and RFC 9484 let a client reach a MASQUE proxy over HTTP/1.1 with `Upgrade: connect-udp` (or `connect-ip`) on a TCP
connection, and the Curl port's `--masque` does so. Decision 1 served HTTP/3 on UDP only, so that client was refused at the TCP connect.

- A `masque` listen URL now binds TCP and UDP on one port, as `https` does with `--http3` (ADR-0082 decision 6): `MasqueUpgradeProtocolServer`
  is an `IConnectionProtocolServer` for the scheme beside `MasqueHttp3ProtocolServer`'s datagram server. `masque` joined `TlsSchemes`, so the
  engine runs the TLS handshake from the first byte (no ALPN); the certificate rule is the one QUIC already imposed.
- Each connection carries one `GET` with `Connection: Upgrade` and an `Upgrade` naming `connect-udp` or `connect-ip`. The request is
  judged by the same `MasqueRequestJudge` as an extended `CONNECT` (scheme `https`, authority from `Host`, or from an absolute-form
  target, which RFC 9112 section 3.2.2 requires a server to accept; login, then path, then the fault plan), so the refusals are the same
  statuses with the same `proxy-status`, written as HTTP/1.1 with `connection: close`; the one change is `allow: GET` on a `405`. A request
  that is not such an upgrade is answered `405` after the login. Success is `101 Switching Protocols` with `connection: Upgrade`,
  `upgrade: <protocol>` and `capsule-protocol: ?1`.
- After the `101` the connection carries the Capsule Protocol (RFC 9297 section 3.2). TCP has no datagram frames, so every HTTP Datagram
  is a `DATAGRAM` capsule (section 3.5), both ways; a capsule over 131072 bytes ends the tunnel. The tunnels (`MasqueUdpTunnel`,
  `MasqueIpTunnel`), their fault stream and their `MasqueTunnelEvent`s (`refused`, `opened`, `closed`) are the HTTP/3 path's, over an
  `IMasqueTunnelStream` whose `Http1MasqueTunnelStream` reads and writes capsules on the connection. A `connect-ip` tunnel the client aborts
  (RFC 9484 section 4.7) is a connection reset.
- Secure by default is unchanged: the same allowed-target rule, the same login, TLS always, and nothing here widens what a peer may do.
  `Proxy-Authorization` is withheld from the exchange log by the HTTP/1.x head redactor.
- To read that head and redact it, the server now references `Surl.HttpMessage.UnitLibrary` beside the four in decision 1's table. It
  is a horizontal library in ADR-0002 decision 3's table (ADR-0070), so no library joins the table; ADR-0002's "Amended" line for this
  ADR records the reference, and `ProtocolIsolationTests.ProtocolServers_IncludeTheMasqueServer_ReferencingOnlyAbstractionsHttp3HttpMessageQuicAndTunnelIp`
  allows exactly those five.

## Consequences

Good:
- A test puts an HTTP/3, DNS or CoAP exchange through a MASQUE proxy on port 0, beside any other protocol, with no raw socket, no
  administrator rights and no network beyond loopback.
- The outbound UDP seam is general: any later server that must send UDP (a relay, a forwarder) takes `IUdpOriginConnector`.
- Every tunnel, login and refusal is on the one event stream, and delay and loss are one rule each.
- Secure by default: loopback only, extended and opt-in, TLS required; the one widening is `--proxy-allow-origin`, which already warns.

Costs and caveats:
- CONNECT-IP is not a router: UDP and ICMP echo only, and TCP only to the instance's own listen URLs on the tunnel address (BL-2800), the rest answered with ICMP; IPv6 is carried when the settings give the tunnel its two IPv6 addresses (BL-2799; IPv4 only otherwise).
- Datagrams to a `surl` UDP listener travel real loopback UDP, so they are subject to kernel buffer drops under load; the in-memory fake has none.
- ICMP echo to a relayed address is dropped (no raw socket), so `ping` through the tunnel works only to the proxy's own address.
- `Proxy-Status` carries a fixed `surl` name, so a test cannot tell proxy versions apart, which NFR-019 wants.
- No connection-bound login (NTLM, Negotiate), because an HTTP/3 request is its own stream.

## Alternatives considered

- **A `Socket` or `UdpClient` in the server.** Breaks the rule that only `Surl.Networking` constructs them and keeps tests off the
  network. Rejected.
- **A datagram-oriented extension of `IOriginConnector`.** It returns an `IConnection` (a byte stream); datagram boundaries are the point
  here, and a stream interface would hide them. Rejected for `IUdpOriginConnector`.
- **An unconnected flow (`SendTo`, `ReceiveFrom`).** CONNECT-UDP relays to exactly one target; an unconnected socket would deliver
  datagrams from anyone and the proxy would filter. The connected flow gets the filter from the seam. CONNECT-IP's many destinations are many flows (decision 5).
- **Raw IP via a TUN device or raw sockets.** Needs rights and a driver, breaks port 0 and determinism, as ADR-0219 found. Rejected.
- **An in-process shortcut to `surl`'s own UDP listeners.** Tests a path no client uses. Rejected (decision 4).
- **Reusing `TunnelSessionEvent`.** No key, no target. Rejected (decision 6).
- **CONNECT-UDP only, CONNECT-IP later.** The report asks for both and the scope here is small enough for one task each; the packet work is
  BL-2689 and BL-2799, not a rewrite.
- **A new horizontal library for the templates and capsules.** Nothing else uses them; they stay in the server (copying, not sharing,
  as ADR-0215 and ADR-0219 did for the AEAD).

## Amendment 2 (2026-12-17, BL-2938): passages that outlived their work

Decided by Claude under Stewart's delegation.

Amendment 1 made the title and Status incomplete, and two passages spoke of built work as future. Corrected in place: the title and Status name both transports; the `Surl.TunnelIp` sentence in the Context says it holds the codecs (BL-2708 to BL-2711 built it); and the Consequences bullet on CONNECT-IP's scope says TCP reaches the instance's own listen URLs on the tunnel address, which BL-2800 built. Decision 5's "later" and decision 1's "in BL-2800" record the order of the work; what is built is as that Consequences bullet now says. The fault `drop` of decision 6 item 4 resets the request stream `H3_REQUEST_REJECTED` on HTTP/3 and aborts the connection on the Upgrade path. No behaviour changes.

## Amendment 3 (2026-12-17, BL-2940): the HTTP/3 server is named for what it serves

Decided by Claude under Stewart's delegation.

`MasqueProtocolServer` served only the UDP half (HTTP/3 over QUIC); since amendment 1 the TCP half is `MasqueUpgradeProtocolServer`, so the bare name hid that the proxy has two servers. It is renamed `MasqueHttp3ProtocolServer` (file, tests `MasqueHttp3ProtocolServerTests`, and every reference), the sibling of `MasqueUpgradeProtocolServer`. The mentions of the old name in decision text above are updated to the new one. No behaviour changes: the registered scheme `masque`, every option, event and the wire behaviour stay as they are.

## Amendment 4 (2026-12-17, BL-2946): the tunnel's own address is the tunnel address

The decision text and the Masque library said "proxy address" for the tunnel's own address in a CONNECT-IP tunnel, while the Glossary (BL-2943) and the WireGuard library say "tunnel address". The decision text above now says "tunnel address", and the code follows: MasqueIpSettings.ProxyAddress and ProxyAddressV6 are TunnelAddress and TunnelAddressV6, with their doc comments, tests and the composition's references. The public options --masque-address and --masque-client-address and the SurlServerOptions members are unchanged. No behaviour changes. Decided by Claude under Stewart's delegation.
