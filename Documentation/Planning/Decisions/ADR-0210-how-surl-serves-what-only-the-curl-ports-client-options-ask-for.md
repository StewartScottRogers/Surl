# ADR-0210 — How surl serves what only the Curl port's client options ask for

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2622, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 1, 4 to
  18, 21 and 23 to 25).
- **Builds on:** [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md) (the oracle),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md) (the extended servers and
  `SURL_EXTENSIONS`), [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3 (horizontal libraries),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles).
- **Amends:** nothing. ADR-0083 decision 1 is read, not changed: its fence is by project name and scheme, and this ADR says
  where a feature on the far side of the fence goes.
- **Acted on by:** the decision tasks BL-2623, BL-2641, BL-2650, BL-2663, BL-2668, BL-2675, BL-2684, BL-2692, BL-2697,
  BL-2703, BL-2715, BL-2723, BL-2730, BL-2738, BL-2745, BL-2757, BL-2763, BL-2772 and BL-2778, and the build tasks behind them
  (BL-2624 to BL-2783).
- **Oracle:** this ADR pins no byte `surl` sends. Pinned upstream curl 8.21.0's `--help all` was read on 2026-12-11 on the
  reference build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778): it has none of `--ssh-jump`, `--sse`,
  `--resumable-upload`, `--webdav-list`, `--webdav-sync`, `--oauth2-client-credentials`, `--dpop`, `--privacy-pass`,
  `--odoh-proxy`, `--odoh-target`, `--wireguard`, `--grpc-web`, `--otel-endpoint`, a named-pipe or a virtual-machine-socket
  option. Its related options are `--oauth2-bearer`, `--proxy-http3` (HTTP/3 to an HTTPS proxy, not MASQUE) and
  `--unix-socket`. Those thirteen are the Curl port's. The Curl port is not evidence.

## Context

ADR-0083 lets the Curl port's client be a live `Integration` client for `Surl.Extended.Protocol.*` servers, which answer
schemes upstream curl lacks. The book's requests are new in kind: most are features of an **original** scheme (`http`,
`https`, `ws`, `sftp`) that only a Curl-port client option exercises. ADR-0003 and the root `CLAUDE.md` say the port is never
"a test client for an original protocol". Nothing yet says where such a feature lives, what judges it, or what switches it
on. Nineteen decision tasks and their chains wait on that.

Two facts shape the answer. First, a feature on an original scheme is still a request pinned upstream curl can send:
`-X`, `-H`, `-d`, `--data-binary`, `--json`, `-T`, `-u`, `-N` send any method, field or body, so the bytes upstream curl sends
are measurable even when the Curl port's option that normally sends them is not. Second, some features are not a request
shape at all but a new kind of listener or tunnel that no curl URL scheme names (WireGuard, MASQUE).

## Decision

### 1. Three kinds of feature, three rules

Every feature the report asks for is exactly one of these. Each decision task names which.

| Kind | Meaning | Lives in |
| --- | --- | --- |
| **A. Feature of an original server** | rides an original scheme and an original server answers it (`http`, `https`, `ws`, `wss`, `sftp`, `scp`) | that server's library, or a horizontal library beside it (decision 3) |
| **B. Feature of an extended server** | rides a scheme an extended server already owns (`grpc`, `grpcs`, `dns`) | that `Surl.Extended.Protocol.*` library |
| **C. New listener or tunnel** | no curl URL scheme names it | a new `Surl.Extended.Protocol.*` server with an extended listen scheme, or, for a bare transport, `Surl.Networking` (decision 4) |

### 2. The oracle, by kind

The specification judges every such feature. The Curl port is never an expected value, a fixture source or ADR evidence, and
the book's Python stand-ins are never references (their recipes may be read for ideas, as code is not a verdict).

- **Unit tests** replay bytes written from the specification's text and examples through the usual fakes. This is the proof.
- **Upstream-curl part.** Where pinned upstream curl can drive the exchange with generic options, its request bytes are
  measured with `Record-CurlExchange.ps1` before any byte is pinned, and an `Integration` test in
  `Surl.Conformance.UnitTests` (`UpstreamCurl...Tests`, Inconclusive when the pinned build is absent) shows it completing
  against `surl`. Upstream curl never drives a computed proof (a DPoP proof, a Privacy Pass token): the test computes it and
  hands it over with `-H`. Where upstream curl cannot speak the exchange at all (WebSocket over HTTP/2, SSH `direct-tcpip`,
  WireGuard), there is no upstream run, and the ADR says so.
- **The Curl port's client** (pinned by SHA-256 in `CurlPortBuilds.json`, never in `UpstreamCurlBuilds.json`):
  - kind A: **never**, in any test, as ADR-0083 decision 1 already says ("no extended server's test may use the port as
    evidence for an original scheme" and no original server's test may use it). The port's option is named in prose only.
  - kind B: **may** be a live client in `Integration` tests in `Surl.Conformance.CurlPort.UnitTests`, class names
    `CurlPortClient<Verb>Surl<Name>Tests`, because the scheme is an extended one. Its output is never an expected value. A
    test asserts on `surl`'s event stream and on served bytes, never on text the port prints.
  - kind C: **may** be a live client in `Integration` tests in the same project, to show a real client establishes the tunnel
    (handshake completed, datagram carried). The assertion is on the event stream of the tunnel layer. What the tunnel
    carries (`http` bytes) is an original scheme and is proved by that server's own tests over TCP, never through the port.
- **When the port and the specification disagree**, the specification wins and the finding is filed on the port's own board
  (ADR-0003 decision 6).

### 3. Placement

- **Kind A** stays in the original server where it is a handler or a route (SSE, resumable uploads, DPoP checks, client hints
  and `Vary`, Privacy Pass origin, compression dictionaries, WebDAV, the OAuth token endpoint and OTLP receiver as
  endpoints of the HTTP server, `direct-tcpip` in the SSH server, subprotocols in the WebSocket server, extended CONNECT in
  `Surl.Http2` and `Surl.Http3`). A piece two servers share, or a piece with its own state machine or format, goes in a new
  horizontal library beside them, and the decision task adds it to ADR-0002 decision 3's table: planning names
  `Surl.ServerSentEvents`, `Surl.WebDav`, `Surl.OpenIdProvider`, `Surl.Otlp`, `Surl.ObliviousHttp`, `Surl.PrivacyPass`,
  `Surl.TunnelIp`. A horizontal library never references a protocol server.
- **Kind B**: gRPC-Web goes in `Surl.Extended.Protocol.Grpc`, ODoH in `Surl.Extended.Protocol.DnsQuery`.
- **Kind C**: WireGuard is `Surl.Extended.Protocol.WireGuard` and the MASQUE proxy `Surl.Extended.Protocol.Masque`, each with
  its own extended listen scheme (the decision tasks choose the names), in `Protocols/Proxy/` (the category folder for a
  proxy or tunnel job), isolated as ADR-0083 decision 1 isolates every extended server. The Windows named pipe and the
  Hyper-V socket or vsock are **transports**, not servers: they are `Surl.Networking` listener kinds behind the existing
  listener seam, reachable by an option on any server, and are not extended servers. The two decision tasks (BL-2692,
  BL-2697) decide the option and the platform guards; they are never run with the Curl port.
- **Primitives** are hand-built from the BCL only, each in its own library with a `.UnitTests` twin held to the four quality
  gates: `Cryptography/Surl.Cryptography.Hpke`, `Surl.Cryptography.BlindRsa`, `Surl.Cryptography.Blake2s`,
  `Surl.Cryptography.Noise`, and `Surl.Jose.UnitLibrary` (beside `Surl.Authentication`). The BCL does what it has
  (`RSA`, `ECDsa`, `AesGcm`, `X25519`-free `ECDiffieHellman` where it applies); the rest is written by hand
  (root `CLAUDE.md`, "Decisions": nothing is left out because the BCL has no primitive). Adding a primitive is not adding a
  package.

### 4. How a feature is switched on

- **Opt-in, secure by default, warned.** Each feature is off until a command-line option, a `SurlServerOptions` member or a
  `start_server` field asks for it; a default run is byte-for-byte today's behaviour. Anything that widens what a peer or a
  test may do (SSH `direct-tcpip` reaches other hosts, an OAuth endpoint issues tokens, a relay forwards) starts with the
  narrowest default (loopback only, fixed clients) and prints a warning on standard error when it is widened, as
  `--proxy-allow-origin` does.
- **`SURL_EXTENSIONS=0`** turns off every kind B and kind C feature, because each lives in an extended server: the server
  is not composed and its scheme or option is refused as an unknown one (ADR-0083 decision 6; the option for a kind B feature
  is refused with `SurlExitCode.UnsupportedProtocol` naming nothing about the switch). It does **not** turn off a kind A
  feature: that feature belongs to an original server, ADR-0083's "an extended server never changes how an original scheme is
  served" cuts both ways, and the switch has one meaning, "no Curl-port-only scheme". A kind A feature's own option is its
  switch. A kind A feature that needs a new extended listen scheme does not exist; if one appears, it is kind C.
- **The named pipe and the virtual-machine sockets** are not extended and are not turned off by the switch; each is an option.

### 5. The three hosts and `--aihelp`

Every feature reaches all three hosts, or the decision task says why not:
- `surl`: an option with its `OptionArgumentType`, categories, `--aihelp` facts, topic prose and example (root `CLAUDE.md`,
  "`surl --aihelp`"), including a kind C scheme's `HelpCategories` row and topic. An example's curl line is upstream curl
  (`-X`, `-H`, `--data-binary`); the Curl port's option may be named in prose only (ADR-0083 decision 8).
- `Surl.Api`: a `SurlServerOptions` member, added never repurposed.
- `surl-mcp`: `start_server`'s `arguments`, or a field, and each new store's operations as tools only where the store already
  has them.

### 6. The stand-in contract per feature

Each feature's ADR states five things, so the book's twins need no glue:
1. **Store.** Which shared store holds its state (a new `sse`, `oauth2`, `otlp`, `webdav` or `uploads` store on
   `Surl.Composition.Stores`, or none), and that a path written by one protocol is readable by the others where the job
   matches (a file PUT over WebDAV is an HTTP `GET` target; an OTLP export is readable from the `otlp` store).
2. **Events.** What it publishes on the instance's one event stream (each exchange, each store change); nothing wires its own
   recorder.
3. **Seed, reset, snapshot.** How a test seeds it (`--seed`, `Seeds`), resets it, snapshots and restores it.
4. **Faults.** Which faults apply (delay, drop, refuse, chosen error, out of space), per listener, account or path.
5. **Time and randomness.** The injected `TimeProvider` for every expiry, nonce lifetime and `Retry`; a seedable random source
   for every nonce, key and token it makes, so a run is repeatable.

### 7. The report's items this ADR governs

| Report item | Feature | Option (planning name) | Specification | Kind | Port client may be an `Integration` client | Decision task |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | SSH `direct-tcpip` | `--allow-tcp-forwarding` | RFC 4254 section 7.2 | A (SSH server, ADR-0051 amendment) | no | BL-2663 |
| 5 | Oblivious HTTP relay and gateway | `--ohttp-gateway`, `--ohttp-relay` | RFC 9458, RFC 9292, RFC 9180 | A | no | BL-2675 |
| 6 | MASQUE proxy | extended listen scheme | RFC 9298, RFC 9484, RFC 9297 | C | yes, tunnel only | BL-2684 |
| 8 | Windows named pipe | `--named-pipe` | Microsoft named pipe documentation | transport | no | BL-2692 |
| 9 | Hyper-V socket, vsock | virtual-machine socket listen option | Hyper-V socket and `AF_VSOCK` documentation | transport | no | BL-2697 |
| 10 | WireGuard peer | extended listen scheme, key and peer options | the WireGuard paper (Noise IKpsk2, 2020 revision), RFC 7693 | C | yes, tunnel only | BL-2703 |
| 4 | Compression dictionaries | `--compression-dictionary` | RFC 9842 | A | no | BL-2668 |
| 22 | Client hints, `Vary` | `--accept-ch`, `--vary` | RFC 8942, RFC 9110 section 12.5.5 | A | no | BL-2772 |
| 11 | gRPC-Web | none (the gRPC server's calls) | gRPC `doc/PROTOCOL-WEB.md` | B | yes | BL-2757 |
| 12 | Server-Sent Events | `--sse` | WHATWG HTML section 9.2 | A | no | BL-2715 |
| 13 | Resumable uploads | `--resumable-uploads` | tus 1.0, IETF resumable-upload draft | A | no | BL-2723 |
| 14 | WebDAV, read-only then writes and locks (also 25) | `--webdav` | RFC 4918 | A | no | BL-2650 |
| 15 | Oblivious DoH | ODoH target and proxy options | RFC 9230 | B | yes | BL-2730 |
| 16 | OAuth 2.0 token endpoint (also 24: OpenID Connect) | `--oauth2-client` and others | RFC 6749, RFC 6750, RFC 7636, RFC 8628, OpenID Connect Core 1.0, RFC 8414 | A | no | BL-2623 |
| 17 | DPoP resource server | `--dpop-required` | RFC 9449 | A | no | BL-2738 |
| 18 | Privacy Pass issuer and origin | issuer and origin options | RFC 9577, RFC 9578, RFC 9474 | A | no | BL-2745 |
| 21 | WebSocket subprotocols | WebSocket subprotocol option | RFC 6455 section 4, each subprotocol's own text | A | no | BL-2763 |
| 23 | OTLP/HTTP receiver | `--otlp-receiver` | OTLP specification, `opentelemetry-proto` | A | no | BL-2641 |
| 24 | OpenID Connect provider | see 16 | see 16 | A | no | BL-2623 |
| 25 | Writable WebDAV | see 14 | see 14 | A | no | BL-2650 |
| 7 | WebSocket over HTTP/2 and HTTP/3 | none (a listener capability) | RFC 8441, RFC 9220 | A | no | BL-2778 |

Items 2 and 3 (an answer to a POST, extra response fields) are not Curl-port-only and are ADR-0201's and ADR-0209's. Items
19 (TLSA zone files) and 20 (the chain crash, ADR-0208) are not features of this kind. Item 22 is not in BL-2622's list but is
the same kind and is governed here. The table lists the items in the order of the decision tasks, not of their numbers.

### 8. How the decision tasks and chains use this

- A decision task names its kind, its specification sections, its Placement, its option, and the five stand-in answers of
  decision 6. It does not reopen decisions 1 to 5.
- A pin task (`Pin pinned upstream curl's ...`) is an `UpstreamCurl...` `Integration` test; it is never a Curl-port test.
- A kind B or C `Integration` task (BL-2737, BL-2762, and the WireGuard and MASQUE ones the decision tasks file) is a
  `CurlPortClient...` class and passes or is Inconclusive when the pinned port build is absent.
- A kind A feature's tests never name the port.

## Consequences

Good:
- One rule for every chain: the specification judges, upstream curl is measured where it can drive the exchange, the port is
  a live client only where the scheme or the tunnel is the port's.
- ADR-0083's fence stays closed for every original server, and `SURL_EXTENSIONS=0` keeps one meaning.
- Each feature is reachable from the three hosts and observable and seedable like the rest of the stand-in.

Costs and caveats:
- A kind A feature that only the port's option exercises has no live client at all in Surl's tests; the proof is the
  specification-replay unit tests and, where it applies, upstream curl with generic options. Accepted: the port never
  validates an original scheme.
- A kind A feature is not turned off by `SURL_EXTENSIONS=0`; a user who wants it off leaves its option unset.
- Placing WireGuard and MASQUE in `Protocols/Proxy/` is an ADR-0079 folder choice, not a new category.

## Alternatives considered

- **Let the port's client be an `Integration` client for kind A features too.** Rejected: it breaks ADR-0003 for an original
  scheme and would bake the port's defects into a server that upstream curl uses.
- **Put every Curl-port-only feature in an extended server and gate it with `SURL_EXTENSIONS`.** Rejected: an extended server
  never changes how an original scheme is served (ADR-0083), and an SSE stream or a DPoP check is an original `http`
  behaviour.
- **Refuse features only the port asks for (ADR-0003 strictly).** Rejected: root `CLAUDE.md` says nothing a complete
  server-side mate needs is left out, and Surl is a stand-in for tests, whose clients are not only curl.
- **Turn kind A features off under `SURL_EXTENSIONS=0` as well.** Rejected: the switch's meaning would then depend on a
  feature's history, not on its scheme.
