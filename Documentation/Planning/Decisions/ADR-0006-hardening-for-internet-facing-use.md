# ADR-0006 — Hardening for internet-facing use

- **Status:** Accepted
- **Date:** 2026-09-28
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-28
- **Amended by:** [ADR-0059](ADR-0059-how-a-protocol-server-tells-a-limit-from-shutdown.md) (section 6: `ExchangeContext.ShutdownToken` tells a limit's cancellation from shutdown)
- **Amended by:** [ADR-0081](ADR-0081-how-surl-serves-http-2.md) (section 5 on an HTTP/2 connection: each limit's `GOAWAY` or `RST_STREAM` code, and `GOAWAY` `NO_ERROR` in place of "close with no bytes" for the idle timeout and maximum duration)
- **Amended by:** [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) (section 5 on an HTTP/3 connection: each limit's QUIC or HTTP/3 error, decision 7; section 4 on QUIC: TLS 1.3 only, with the cipher suites ADR-0082 decision 3 names rather than the operating system's)
- **Amended by:** [ADR-0088](ADR-0088-how-surl-serves-the-http-connect-proxy-and-the-https-proxy.md) (section 1: `--max-request-head` is also enforced by `Surl.Protocol.HttpProxy`, on curl's request head and on the origin's response head; each limit's answer on the proxy is ADR-0088 decision 7's)
- **Amended by:** [ADR-0092](ADR-0092-how-the-dns-server-answers-dns-and-its-encrypted-transports.md) (section 1: `--max-message` also bounds a DNS message over TCP, DNS over TLS and DNS over QUIC; section 5: the DNS server's answer to each limit on each transport is ADR-0092 decision 6's)
- **Amended by:** [ADR-0097](ADR-0097-how-the-coap-server-answers-coap-and-coaps.md) (section 5: the CoAP server's answer to each limit, `5.03` with Max-Age for a refused `coap` flow and `4.13` with Size1 for a message or upload too large, is ADR-0097 decision 7's)
- **Amended by:** [Amendment 3](#amendment-3-bl-2138-2026-11-28) of this record (section 5: the NATS and STOMP slow-consumer errors have the one-second write deadline too, not five seconds)
- **Amended by:** [ADR-0052](ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md) Amendment 1 (section 5: no FTP exception - an upload answered `552` closes its data connection gracefully, never with a reset, and the `552`, on a control connection that stays open, has the one-second write deadline)
- **Amended by:** [ADR-0117](ADR-0117-how-the-webtransport-server-answers-webtransport.md) decision 6 (section 5: at `--max-time` a `webtransport` connection drains its sessions for five seconds and then closes with bytes, in place of "close with no bytes"; it stands, as [Amendment 4](#amendment-4-bl-2188-2026-11-28) says)
- **Amended by:** [Amendment 4](#amendment-4-bl-2188-2026-11-28) of this record (section 5 on QUIC: the one second bounds queueing, not delivery; a WebTransport session's closing writes have it, counted from the violation or from the end of the drain; the HTTP/3 and DNS over QUIC limit closes wait for no write of the client's and have no timer; the QUIC closing period follows and is outside it)
- **Amended by:** [Amendment 5](#amendment-5-bl-2207-2026-11-28-the-fin-answering-a-webtransport-clients-own-close-has-the-one-second-too) of this record (section 5 on `webtransport`: the `FIN` answering the client's own close has the one second, then the server's half of the `CONNECT` stream is reset `WT_SESSION_GONE`)
- **Amended by:** [Amendment 6](#amendment-6-bl-2158-2026-11-28-one-head-clock-covers-an-implicit-tls-handshake-and-the-first-head) of this record (sections 1 and 4: one head clock covers an implicit-TLS handshake and the first head, and starts after an `accept`-stage delay; an in-protocol TLS upgrade has a head timeout of its own; which transports and protocols time the first head otherwise; not built at the time of the amendment)
- **Amended by:** [Amendment 7](#amendment-7-bl-2206-2026-11-29-section-5s-write-deadline-on-an-http2-stream) of this record (section 5 on an HTTP/2 stream: a limit's refusal has the one second, and past it the whole connection closes with nothing more written; a refusal that is no limit's has no deadline on a stream)
- **Amended by:** [Amendment 8](#amendment-8-bl-2274-2026-11-29-a-limit-during-an-in-protocol-tls-upgrade-writes-nothing) of this record (section 5: the idle timeout or maximum duration during an in-protocol TLS upgrade writes no limit reply and resets nothing; built for SMTP)
- **Amended by:** [Amendment 9](#amendment-9-bl-2145-2026-12-02-which-version-numbers-a-peer-may-be-sent) of this record (section 3: surl's, .NET's and the operating system's version are never sent; a constant naming the protocol or product semantics followed may be, as NATS, Redis and Azure Storage do; MCP `serverInfo.version` is the one exception)
- **Amended by:** [Amendment 10](#amendment-10-bl-3087-2026-12-30-the-http-directory-index) of this record (section 2: what the HTTP directory index under `--list-directories` is)
- **Amended by:** [Amendment 11](#amendment-11-bl-3109-2026-12-30-links-a-peer-makes) of this record (section 2: links a peer makes are off unless `--allow-peer-links`; ADR-0242)

## Context

Stewart answered the product overview's open question 3 on 2026-09-28: Surl is built to
be exposed to the internet, not only to answer on loopback in a test. Until then nothing
bounded what a peer may make `surl` hold: connections, time, memory, disk, or what a
reply reveals. This ADR fixes the security posture as numbers and rules a test can pin,
so the command-line ADR (BL-003) carries each configurable limit as an option and the
serving tasks build it in.

Two rules bound every choice:

- **Fidelity to upstream curl stays the target** (product overview, "Non-goals"). A
  default limit must never make an exchange that pinned upstream curl 8.21.0 makes with
  its own defaults fail. Where an unusual but legitimate curl invocation could exceed a
  default, the limit is configurable, and 0 turns it off.
- **Base class library only.** Every limit is a counter, a size check or a timer on the
  exchange context's `TimeProvider` (ADR-0004, section 5); no package.

Inputs: the listener seam and exchange context (ADR-0004), the exit-code table
(ADR-0005), and `Foundation/Surl.Content.UnitLibrary/CLAUDE.md` (a request path never escapes the
content store's root).

### What upstream curl 8.21.0 does by default

From the pinned build's own manual (`curl --manual`, recorded with
`Record-CurlExchange.ps1 -NoServer`, 2026-09-28; build
`C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256
`0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`):

| curl default | Value | What it bounds on Surl's side |
| --- | --- | --- |
| `--parallel-max` | 50 transfers at once with `-Z`, up to 65535 | concurrent connections from one address |
| `--parallel-max-host` | 0 (unlimited) | concurrent connections from one address |
| `--max-time` | none: a transfer may take as long as it takes | maximum exchange duration |
| `--keepalive-time` | 60 seconds of idle before TCP keepalive probes | nothing: TCP probes carry no data and do not reset Surl's idle timer |
| `--expect100-timeout` | 1 second waiting for `100 Continue` | nothing: curl sends the body anyway |

libcurl keeps an idle connection in its cache for reuse for up to 118 seconds
(`CURLOPT_MAXAGE_CONN`, https://curl.se/libcurl/c/CURLOPT_MAXAGE_CONN.html, read
2026-09-28). A connection Surl closes sooner is not a failure - curl notices the dead
connection and opens a new one - but an idle timeout above 118 seconds never makes it
retry.

### What upstream curl 8.21.0 negotiates over TLS

Measured with `Record-CurlExchange.ps1 -Tls -TlsProtocol …` (the `-TlsProtocol`
parameter was added by BL-024 for this), same build, `https://127.0.0.1:18443/`,
2026-09-28:

| Server accepts | curl arguments | Exit code | First line of stderr |
| --- | --- | --- | --- |
| TLS 1.2 only | `-sS -k` | 0 | (none) |
| TLS 1.3 only | `-sS -k` | 0 | (none) |
| TLS 1.2 and 1.3 | `-sS -k -v` | 0 | (verbose; `ALPN: curl offers http/1.1`) |
| TLS 1.2 and 1.3 | `-sS -k --tls-max 1.1` | 35 | `curl: (35) schannel: failed to receive handshake, SSL/TLS connection failed` |
| TLS 1.2 only | `-sS -k --tlsv1.3` | 35 | `curl: (35) schannel: failed to receive handshake, SSL/TLS connection failed` |

So the pinned build negotiates TLS 1.2 and TLS 1.3 with its defaults, and needs an
explicit `--tls-max 1.1` or lower to ask for anything older.

### What upstream curl 8.21.0 reports for a refusal

Same build and tool, plain HTTP, 2026-09-28:

| Server sends | curl arguments | Exit code | stderr |
| --- | --- | --- | --- |
| `HTTP/1.1 503 Service Unavailable`, `Content-Length: 0`, `Connection: close` | `-sS -f` | 22 | `curl: (22) The requested URL returned error: 503` |
| nothing, then closes | `-sS` | 52 | `curl: (52) Empty reply from server` |
| `HTTP/1.1 431 Request Header Fields Too Large`, `Content-Length: 0`, `Connection: close` | `-sS -o NUL -w %{http_code}` | 0 | (none); stdout `431` |

A status line tells curl's user why; a bare close only says "empty reply". Surl
therefore answers a refusal in the protocol's own words wherever the protocol has them.

## Decision

Every numeric limit below takes a whole number; durations are in seconds and accept a
decimal fraction with a dot, as curl's own time options do. **0 means no limit.** A
negative, non-numeric or out-of-range value is a command-line error: `FailedInit` (2,
ADR-0005). No limit being reached ever ends the `surl` process or changes its exit code;
it ends one connection or one exchange, and the verbose log notes which limit and why.

The option names below are the ones BL-003's option table carries. Where upstream curl
has an option with the matching meaning on the client side, surl keeps curl's name
(`--max-time`, `--max-filesize`, `--tlsv1.2`, `--tls-max`); the rest are Surl's own.

### 1. Resource limits

| Limit | Default | Option | Enforced by |
| --- | --- | --- | --- |
| Concurrent connections and datagram flows, all listeners together | 1024 | `--max-connections <n>` | `Surl.Core` |
| Concurrent connections and datagram flows from one remote IP address | 100 | `--max-connections-per-address <n>` | `Surl.Core` |
| Exchange idle timeout | 120 s | `--idle-timeout <seconds>` | `Surl.Core` |
| Maximum exchange duration | 3600 s | `--max-time <seconds>` (`-m`) | `Surl.Core` |
| Head timeout (slow-sender defence) | 30 s | `--head-timeout <seconds>` | each protocol server, from `ExchangeLimits` |
| Maximum request head: HTTP/1.x and RTSP | 102400 bytes (100 KiB) | `--max-request-head <bytes>` | `Surl.Protocol.Http`, `Surl.Protocol.Rtsp` |
| Maximum command line: FTP, SMTP, IMAP, POP3, DICT, Gopher | 8192 bytes, line ending included | `--max-line <bytes>` | each line-oriented protocol server |
| Maximum framed message: MQTT packet, LDAP message, SMB message, SSH packet, WebSocket frame, HTTP/2 and HTTP/3 header block | 1048576 bytes (1 MiB) | `--max-message <bytes>` | each binary-framed protocol server |
| Maximum upload: a request body, an uploaded file, an SMTP message, an MQTT `PUBLISH` payload | 104857600 bytes (100 MiB) | `--max-filesize <bytes>` | each protocol server that receives one, checked again by `Surl.Content` as it writes |

What each limit means:

- **Connections.** An IP address is compared after mapping an IPv4-mapped IPv6 address
  to IPv4. A datagram flow (TFTP, ADR-0004 section 3) counts as one connection. The
  defaults leave room for two default `curl -Z` runs from one address at once (50 each)
  and for about ten such peers in total; a test harness that needs more raises them.
- **Idle timeout.** An exchange is idle while no byte moves in either direction on any
  of its transports. Bytes on an FTP data connection belong to the exchange that opened
  it, so a long FTP download never idles its control connection out. A peer that stops
  reading is idle too: a write that makes no progress for the idle timeout ends the
  exchange. 120 s is above libcurl's 118-second connection-cache age, so a connection
  curl may still reuse is never closed under it. An interactive TELNET session idles
  out after 120 s unless the option raises it.
- **Maximum exchange duration.** Measured from accept (or a flow's first datagram) to
  the end of `ServeAsync`. Upstream curl sets no transfer time limit, so an hour is a
  guard against a peer that trickles one byte before every idle timeout, not a
  transfer budget; a longer transfer raises it or passes 0.
- **Head timeout.** The time a peer has to deliver a complete request head (HTTP, RTSP)
  or command line (the line-oriented protocols), or first packet (the binary-framed
  ones). On a new connection the clock starts at accept and includes the TLS handshake,
  so a peer that never finishes a handshake is dropped after it too. On a kept-alive
  connection, and between commands, it starts at the first byte of the next head or
  line; until then the idle timeout governs. It does not apply to request bodies or
  uploads, and not to TELNET, whose lines a person types.
- **Sizes.** A head or line is counted from its first byte to its terminating
  `CRLF CRLF` or `CRLF` inclusive. TFTP needs no size limit: its request is one datagram
  and a datagram is bounded by the transport. `--max-filesize` keeps curl's name and
  turns its meaning around: curl refuses to download more than it, surl refuses to
  receive more than it. A server that can say the limit before the body arrives does so
  (SMTP `SIZE` in its `EHLO` reply, HTTP answering `Expect: 100-continue` with the
  refusal instead of `100 Continue`).

### 2. What a server exposes by default

| Exposure | Default | Option that changes it |
| --- | --- | --- |
| Uploads (HTTP `PUT` and `POST` bodies written to the store, FTP `STOR`/`APPE`, TFTP `WRQ`, SFTP and SCP writes, SMB writes) | **off**: refused | `--allow-uploads` |
| Directory listings (an HTTP directory index, FTP `LIST`/`NLST`/`MLSD`, a Gopher menu of a directory, SFTP `READDIR`, SMB directory queries) | **off**: refused | `--list-directories` |
| Symbolic links, junctions and other reparse points inside the content store's root | **not followed**: answered as absent | `--follow-symlinks` follows one only when its final target resolves inside the root |
| Dot-files: any path with a segment that starts with `.` | **hidden**: answered as absent, and left out of every listing | `--serve-dot-files` |

- A link whose target resolves outside the root is refused whatever the options
  (`Foundation/Surl.Content.UnitLibrary/CLAUDE.md`).
- "Answered as absent" means the protocol's not-found answer, identical to the answer for
  a path that does not exist, so a peer cannot tell a hidden entry from a missing one.
  A refused listing is answered as absent too. A refused upload gets the protocol's
  "not permitted" answer (HTTP 405 with an `Allow` header, FTP 550, TFTP error 2).
- Each listen URL names the address it binds; surl binds every interface only when the
  URL says `0.0.0.0` or `[::]`, never by default. BL-003 decides the listen-URL grammar
  and must not introduce a host-less URL that binds every interface.

### 3. What a peer may learn

- **Error text sent to a peer is fixed text chosen by the protocol server**: a status
  line and reason phrase, a reply code and a short sentence from the server's own table.
  It never contains a local file-system path, the content store's root, an exception
  message or type, a stack trace, an operating-system error text or number, or a user
  name of the host. A path the peer itself sent may be echoed only after rendering as in
  the next point.
- **No version number in a banner.** A server may name itself `surl` (HTTP `Server:
  surl`, an FTP `220` greeting) but never states surl's, .NET's or the operating
  system's version. `surl --version` on the command line is the place for that.
- **Untrusted bytes are escaped in the verbose log.** Every byte that came from a peer
  (in `BytesReceived`, and in any `Note` text built from a peer's bytes: a path, a
  header value, a user name) is rendered as itself only when it is printable ASCII,
  0x20 to 0x7E, except backslash. Every other byte - C0 controls including ESC, DEL,
  and every byte from 0x80 up - and backslash itself are rendered as `\xHH` with two
  upper-case hex digits; CR and LF are rendered as `\r` and `\n`, and the log may start
  a new line after `\n`. No byte a peer chose therefore reaches the operator's terminal
  as a control sequence, and the rendering is reversible. BL-003 fixes the rest of the
  log line format. Bytes Surl sends are rendered the same way, so one rule covers both
  directions.
- The verbose log is the operator's, and may name local paths and exception messages.

### 4. TLS minimums

- `Surl.Networking` accepts **TLS 1.2 and TLS 1.3** by default, the two versions pinned
  upstream curl 8.21.0 negotiates with its own defaults (measured above). SSL 2, SSL 3,
  TLS 1.0 and TLS 1.1 are refused.
- The options keep curl's names and set the same bounds from the server's side:
  `--tlsv1.0`, `--tlsv1.1`, `--tlsv1.2` (the default) and `--tlsv1.3` set the lowest
  version accepted; `--tls-max <1.0|1.1|1.2|1.3>` sets the highest. A lowest version
  above the highest is `FailedInit` (2). Lowering the minimum is the operator's choice;
  whether the operating system's TLS stack will then negotiate TLS 1.0 or 1.1 is the
  platform's (Windows 11 Schannel disables both on the server side by default), and
  surl does not work around it.
- Cipher suites are the operating system's defaults. .NET's `CipherSuitesPolicy` is
  not supported on Windows, and one rule must hold on all three platforms.
- The TLS handshake is inside the head timeout (section 1).
- **Constraints on BL-002's TLS contract:** the server-side TLS options carry the
  accepted versions as `System.Security.Authentication.SslProtocols` built from the two
  options above; the handshake takes the exchange's head-timeout cancellation; the
  server side sets `SslServerAuthenticationOptions.AllowRenegotiation` to `false`
  (client-initiated renegotiation is a known CPU-exhaustion lever); and a failed or
  timed-out handshake ends the connection with no bytes written after the TLS alert and
  a verbose-log note. BL-012 confirms with the pinned build that curl's defaults still
  complete with renegotiation off; if they do not, a new ADR supersedes that point.

### 5. When a limit is hit

| Limit | HTTP, RTSP | FTP, SMTP | IMAP | POP3 | DICT | Gopher, TELNET, TFTP, MQTT and other framed protocols |
| --- | --- | --- | --- | --- | --- | --- |
| Too many connections (total or per address) | `503 Service Unavailable`, `Connection: close`, then close | `421` reply, then close | untagged `* BYE`, then close | `-ERR`, then close | `420` reply, then close | close with no bytes (TFTP: error packet 0 through `IDatagramRefusalWriter`, then the flow ends) |
| Head timeout | `408 Request Timeout`, `Connection: close`, then close, if any byte of the head arrived; otherwise close with no bytes | `421`, then close | `* BYE`, then close | `-ERR`, then close | `420`, then close | close with no bytes |
| Head or line too long | `431 Request Header Fields Too Large`, `Connection: close`, then close | `500`, then close | tagged `BAD` when the tag was read, else `* BYE`; then close | `-ERR`, then close | `500`, then close | close with no bytes |
| Framed message too long | (HTTP/2, HTTP/3: the protocol's own error, then close) | n/a | n/a | n/a | n/a | the protocol's own error where it has one (SSH `DISCONNECT`), then close; MQTT: close with no bytes |
| Upload too large | `413 Content Too Large`, `Connection: close`, then close | FTP `552`, SMTP `552`; the partial upload is deleted | tagged `NO` | n/a | n/a | TFTP error 3; MQTT: close with no bytes; the partial upload is deleted |
| Idle timeout, maximum duration | close with no bytes | `421`, then close | `* BYE`, then close | close with no bytes | close with no bytes | close with no bytes |

- **MQTT closes without a reply.** Upstream curl speaks MQTT 3.1.1, in which a server
  sends no `DISCONNECT` and has no reason codes (those are MQTT 5.0); 3.1.1 says a
  server that cannot go on closes the network connection, so Surl does.
- **Every hit is a graceful close**: the refusal is written with a write deadline of one
  second, then the connection completes its writes and is disposed (ADR-0004 section 2).
  Surl never reads more than the limit to be polite, and never resets a connection for
  a limit; `Abort` stays for a peer that broke the protocol.
- **A connection past a connection limit** is accepted, answered as above and closed at
  once, without a TLS handshake on a secure listener (a secure refusal is a bare close)
  and without being counted against the limits or given an `ExchangeId`. Exchanges
  already running are unaffected.
- **Exit codes.** None: hitting a limit never ends the process (see the head of this
  section). An invalid limit value on the command line is `FailedInit` (2).
- The exact reply texts are pinned by each protocol server's task, measured against
  pinned upstream curl as ADR-0003 requires; the status and reply codes above are what
  they measure.

### 6. How the limits reach the code

- **`ExchangeLimits`** (new, `Surl.Protocol.Abstractions`): a sealed record carrying
  `HeadTimeout` (`TimeSpan`, `Timeout.InfiniteTimeSpan` when 0), `MaxRequestHeadBytes`,
  `MaxLineBytes`, `MaxMessageBytes` and `MaxUploadBytes` (`long`; 0 is no limit), with a
  static `Default` holding this ADR's defaults. `ExchangeContext` gains a `Limits`
  member, the "later member" ADR-0004 section 5 leaves room for. Idle timeout and
  maximum duration are not on it: `Surl.Core` enforces them by cancelling
  `ExchangeContext.CancellationToken`, which every server already honours.
- **`IConnectionRefusalWriter`** (new, `Surl.Protocol.Abstractions`): an optional
  interface a connection protocol server implements beside `IConnectionProtocolServer`,
  `ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal,
  CancellationToken cancellationToken)`, with `ConnectionRefusal` an enum
  (`TooManyConnections`, `TooManyConnectionsFromAddress`). `Surl.Core` calls it for a
  connection past a limit on a plaintext listener; a server that does not implement it
  gets a bare close.
- **`IDatagramRefusalWriter`** (new, `Surl.Protocol.Abstractions`): the same for a
  datagram protocol server, `ValueTask WriteRefusalAsync(IDatagramFlow flow,
  ConnectionRefusal refusal, CancellationToken cancellationToken)`. `Surl.Core` calls it
  for a flow past a limit, then disposes the flow; the TFTP server answers with error
  packet 0. A server that does not implement it has the flow disposed with no reply.
- **`Surl.Content`** takes the exposure settings of section 2 and `MaxUploadBytes` as
  constructor options, so every protocol server gets the same answers.
- **`Surl.Networking`** takes the accepted TLS versions (section 4).
- **`Surl.Cli`** parses every option in sections 1, 2 and 4 (BL-003's table, BL-014's
  parser); **`Surl.Console`** hands the values to each library.

## Alternatives considered

- **Keep everything unlimited, and tell operators to put Surl behind a reverse proxy.**
  Rejected: Stewart asked for Surl itself to be hardened, and many of Surl's protocols
  (FTP, SMTP, TFTP, MQTT) have no common reverse proxy.
- **Stop accepting when a connection limit is reached, leaving new connections in the
  kernel backlog.** Rejected: curl then waits up to its 300-second connect timeout and
  learns nothing; an answer in the protocol's words says why at once.
- **Answer a hidden or refused path with 403.** Rejected: 403 confirms the entry exists.
- **Rate-limit new connections per address per second.** Not decided here: the
  concurrency, head-timeout and duration limits bound what one address can hold, and a
  volumetric flood is for the network in front of any server. A later ADR may add one.
- **An idle timeout of 60 s, as many web servers use.** Rejected: under libcurl's
  118-second connection-cache age it makes curl retry on a fresh connection, a
  difference in behaviour a conformance test would see.

## Consequences

- BL-003's option table carries every option in sections 1, 2 and 4 with these defaults.
- BL-002's TLS contract takes the constraints in section 4.
- BL-025 enforces the `Surl.Core` rows of section 1 and the connection refusals of
  section 5.
- Changing a default is a new ADR that supersedes the number here; adding a limit is a
  new ADR too.
- Follow-up implementation tasks, filed by BL-024 and listed in its Log, one per project:
  `Surl.Protocol.Abstractions` (`ExchangeLimits`, `ExchangeContext.Limits`,
  `IConnectionRefusalWriter`, `IDatagramRefusalWriter`), `Surl.Content` (exposure defaults and the upload limit),
  `Surl.Networking` (TLS versions and renegotiation), `Surl.Output` (escaped rendering
  of untrusted bytes), `Surl.Protocol.Http` (head timeout, head size, upload size and
  refusal replies), and the Phase 1 protocol servers `Surl.Protocol.Dict`,
  `Surl.Protocol.Gopher`, `Surl.Protocol.Mqtt` and `Surl.Protocol.Tftp`. The Phase 2 and
  later servers (FTP, SSH, SMTP, IMAP, POP3, WebSocket, LDAP, SMB, RTSP) take their rows
  of sections 1 and 5 as part of their own serving tasks.

## Amendment 1 (BL-1394, 2026-11-19)

Decided by Claude under Stewart's delegation: "no byte moves in either direction" means silence the
peer causes. A server-side `delay` fault is not the peer's idle time, so the idle clock is stopped while a
`delay` rule holds the exchange, at both stages the rule has: `accept` (`ServingEngine.cs`,
`ApplyAcceptDelayOrFindDropAsync`) and `command` (`CommandStageFaults.cs`, ADR-0141). The wait still counts
against `--max-time`. A delay fault exists to make the server slow; `--idle-timeout` closing the connection
would defeat it. `surl --aihelp` states this in its limits and fault paragraphs.

## Amendment 2 (BL-1416, 2026-11-21)

Decided by Claude under Stewart's delegation: a connection refused for being past `--max-connections` or
`--max-connections-per-address` waits `ConnectionLimits.RefusalSettleDelay` (50 ms on the command line, on the
engine's `TimeProvider`) before its refusal is written. Evidence: Release runs 44827681338 (FTP) and 44920264373
(IMAP) on osx-arm64 showed surl accepting and refusing curl's very connection while curl reported
`Failed to connect ... Undefined error: 0` (exit 7, not 28 or 8): the refusal and close reached curl before its
non-blocking connect check. The listener and backlog were fine. Shutdown ends the wait; a delay of zero (the
default for a limit built any other way) writes at once. No test tolerates exit 7.

## Amendment 3 (BL-2138, 2026-11-28)

Decided by Claude under Stewart's delegation: the slow-consumer error of `nats`, `natss`, `stomp` and `stomps`
(`-ERR 'Slow Consumer'`, and `ERROR` `message:Resource limit exceeded`) is no exception to section 5. Its write
deadline is **one second** on the exchange's `TimeProvider`, as for every other limit. It replaces the five
seconds [ADR-0113](ADR-0113-how-the-nats-server-answers-nats-and-natss.md) decision 8 first gave the NATS
server, and gives [ADR-0118](ADR-0118-how-the-stomp-broker-answers-stomp-and-stomps.md) decision 8, which named
no time, the same number. At the time of this amendment both servers still wait five seconds; BL-2140 (NATS) and
BL-2141 (STOMP) change them.

- **When the second starts and what it covers.** For a slow consumer it starts when the server cuts the consumer
  off: the write in progress has been cancelled and the bytes still queued are discarded. It covers writing the
  error and completing the writes. For any other limit it starts at the violation and also covers the bytes queued
  ahead of the error.
- **Past it** the server gives up on the error, notes that in the exchange log, and closes without aborting the
  connection. The STOMP broker's linger (ADR-0118 decision 6) exists so that a written `ERROR` is read before the
  close, so it follows only an `ERROR` written, and writes completed, within the deadline; as for the HTTP
  server's drain (ADR-0024 decision 1), none follows a missed one.

What the code must do:

- **NATS:** the server must give up on writing any `-ERR` it closes the connection for at a limit, `'Slow Consumer'`
  included, and on completing its writes, once one second has passed on `context.TimeProvider` as timed above, and
  then close the connection without aborting it.
- **STOMP:** the broker must give up on writing any `ERROR` it closes the connection for at a limit,
  `Resource limit exceeded` for a slow consumer included, and on completing its writes, once one second has passed
  on `context.TimeProvider` as timed above, and then close the connection without aborting it and without lingering.

For a stand-in, a test that forces a slow consumer and keeps its reads stalled advances its clock by one second,
and the exchange ends.

Rejected: **a named exception to section 5 that keeps five seconds**, on the ground that a consumer slow by
definition needs longer to take the error. A consumer cut off here already has 64 MiB unwritten ahead of the error,
so a transport that does not take one short line within a second is unlikely to take it within five, and the four
extra seconds hold a connection that counts against `--max-connections`. The error is best effort either way
(ADR-0113 decision 7's table, ADR-0118 decision 8's), and a second number would make one rule, and NFR-017,
carry an exception that no client or test needs.

## Amendment 4 (BL-2188, 2026-11-28): section 5's write deadline on QUIC

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"). It covers HTTP/3
([ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) decision 7), WebTransport
([ADR-0117](ADR-0117-how-the-webtransport-server-answers-webtransport.md) decisions 6 and 8) and DNS over QUIC
([ADR-0092](ADR-0092-how-the-dns-server-answers-dns-and-its-encrypted-transports.md) decision 6). What it says of the
code comes from reading it on 2026-11-28; nothing was run, and nothing of upstream curl's was measured for it. No byte
of `https` or `dns` changes; `webtransport` is judged by its specification (ADR-0083).

### What can block on QUIC

| Call on `Surl.Quic`'s `QuicApplicationConnection` | Waits for the client? |
| --- | --- |
| `WriteAsync` with data | **Yes.** It queues only what keeps the stream's bytes not yet in a sent packet within `MaxUnsentLength` (65536); past that it waits for the client's `MAX_STREAM_DATA`, `MAX_DATA` or acknowledgements (ADR-0082 amendment 3), until its token is cancelled or the connection ends |
| `WriteAsync` with no data, the `FIN` alone | No |
| `ResetAsync`, `ResetAtAsync`, `StopSendingAsync` | No: the frame is queued and what can be sent is sent |
| `CloseAsync` | No: `QuicServerConnection.Close` drops everything else waiting to be sent and queues `CONNECTION_CLOSE`, which the congestion window does not hold back (ADR-0082 amendment 2) |

Each of these also takes the connection's one lock, which no call holds while it waits for the client, and hands its
datagrams to `IDatagramFlow.SendAsync` under it. Over UDP that ends in `Socket.SendToAsync`, which waits for no answer
from the client. Whether the operating system's UDP send can pend, on a full send buffer for example, was not measured,
and Surl sets no time limit on it.

No call waits for a queued frame to be delivered or acknowledged. After `CONNECTION_CLOSE` the application's side of
the connection ends at once, and `QuicDatagramFlowLoop` keeps the flow, and so the exchange, through the closing state:
three probe timeouts as measured at the close, the client's `max_ack_delay` included (ADR-0082 amendments 2 and 6), on
the instance's `TimeProvider`.

### Decision

1. **On QUIC, "written" means queued.** The one second bounds queueing what the refusal sends, and completing the
   writes is queueing the `FIN` or the `CONNECTION_CLOSE`. Delivery is QUIC's: a frame is sent, and sent again, for
   as long as the connection holds it. The closing state is not a write, and the deadline does not cover it.
2. **A refusal or close that cannot wait on the client has no timer of its own.** It is queued at the violation, and
   nothing between the two waits for the client:

   | Refusal or close | Queued |
   | --- | --- |
   | HTTP/3 `H3_EXCESSIVE_LOAD` closing the connection for a frame past `--max-message` | once the connection's other streams are cut off |
   | HTTP/3 `:status 431` (`--max-message`) and `413` (`--max-filesize`) | at once: a request stream with no answer yet holds far less than 65536 bytes |
   | HTTP/3 `H3_REQUEST_INCOMPLETE` (`--head-timeout`) and a capsule's `H3_EXCESSIVE_LOAD` reset | at once |
   | HTTP/3 on `https` at `--max-time`: `GOAWAY`, then `H3_NO_ERROR` | once the open streams are cut off; `GOAWAY` goes on the control stream, which holds only `SETTINGS` and `GOAWAY` |
   | DNS over QUIC `DOQ_PROTOCOL_ERROR` for a message past `--max-message` | once the connection's other streams are cut off |
   | DNS over QUIC at `--max-time`: `DOQ_NO_ERROR` | once the open streams are cut off |
   | QUIC's own: the handshake past `--head-timeout`, `STREAM_LIMIT_ERROR`, `FLOW_CONTROL_ERROR` | by `Surl.Quic` at the violation |
   | WebTransport: the session limit's `H3_REQUEST_REJECTED`, `WT_FLOW_CONTROL_ERROR`, `WT_BUFFERED_STREAM_REJECTED` | at once: stream resets, no data |

   A flow past a connection limit keeps the serving engine's one-second `RefusalWriteDeadline` around its
   `IDatagramRefusalWriter` call. A `--max-time` reached before the handshake completes stops the flow with no bytes
   on all three servers.
3. **A WebTransport session's data limit has the one second, from the violation.** For `WT_CLOSE_SESSION` code 1
   (`--max-filesize`) it covers ending the session's streams, the bytes queued ahead on the `CONNECT` stream, the
   capsule and the `FIN`. Past it the server notes that in the exchange log and resets the `CONNECT` stream,
   `RESET_STREAM` and `STOP_SENDING` `H3_EXCESSIVE_LOAD`. The session has then ended, and the connection, with any
   other session on it, stays open. A stream reset is not the connection reset section 5 rules out.
4. **`--max-time` on `webtransport` keeps ADR-0117 decision 6, and the one second follows the drain.** That decision
   stands: `WT_DRAIN_SESSION` and `GOAWAY`; the sessions served until the request streams open at `GOAWAY` are done,
   or until the five seconds of `WebTransportApplicationProtocol.ShutdownGrace` have passed since the cancellation;
   then `WT_CLOSE_SESSION` code 0, `FIN` and `CONNECTION_CLOSE` `H3_NO_ERROR`. The grace is a drain in which the
   session works, not a refusal's write window. The one second starts when the drain cuts a session off, at the latest
   five seconds after the cancellation, and covers `WT_DRAIN_SESSION` if it is still unwritten, the other bytes queued
   ahead, `WT_CLOSE_SESSION` and the `FIN`. Past it the server notes that in the exchange log, gives up, and closes
   the connection `H3_NO_ERROR`, so the `CONNECTION_CLOSE` is queued within six seconds of `--max-time`. Shutdown runs
   the same writes with the same bound, which is not linked to `ShutdownToken`, already cancelled by then (as ADR-0090
   decision 4 has it for HTTP/2).
5. **The bytes queued ahead include a write already begun on the `CONNECT` stream.** Under 3 and 4 the server lets it
   finish within the same second and never queues `WT_CLOSE_SESSION` behind part of a frame; if it cannot finish, the
   deadline has passed.
6. **A connection error writes nothing on a session.** Outside a shutdown drain, a session cut off because its
   connection failed, by `H3_EXCESSIVE_LOAD` on another stream for example, writes no capsule: ADR-0117 decision 6
   gives `server shutting down` to shutdown and `--max-time` only, and the `CONNECTION_CLOSE` is the whole answer. A
   connection that fails during a drain is under 4: the session's closing writes get the second, then the
   `CONNECTION_CLOSE` carries the error's code.
7. **A delay fault is not cut short.** A fault rule's delay already holding another stream's request or query on the
   connection waits on the exchange's cancellation alone (`CommandStageFaults`), so a connection close of decision 2
   is queued when the hold ends: after its delay, or when `--max-time` or shutdown cancels the exchange. It is
   misbehaviour the operator asked for, not a client stalling a write.

At the time of this amendment the code differs from decisions 3 to 6 in `WebTransportSession` alone.
`CloseForDataLimitAsync` and `CloseForShutdownAsync` write with `CancellationToken.None` and no deadline, so a client
that keeps its connection alive while the `CONNECT` stream can take no more holds the close, the exchange past
`--max-time`, and `surl`'s shutdown. A write on that stream cut off part way can be followed by the close capsule. A
session cut off by a connection error also runs `CloseForShutdownAsync`, ahead of the `CONNECTION_CLOSE`.

### What a test sees (stand-in)

Every time is on the instance's `TimeProvider`. A write waits only when it would leave more than 65536 bytes of its
stream not yet in a sent packet; below that, `WT_CLOSE_SESSION` is queued at once and no deadline passes, whether or
not the client ever reads it. To stall a `CONNECT` stream, a test sends `DATAGRAM` capsules, which are echoed on it,
withholds that stream's credit, and keeps the connection alive. Once decisions 3 to 6 are built:

| The client | Observes |
| --- | --- |
| Stalls a WebTransport `CONNECT` stream, then passes `--max-filesize` | Its session streams end `WT_SESSION_GONE` at once; one second after the violation the `CONNECT` stream is reset and stopped `H3_EXCESSIVE_LOAD`; the connection stays open |
| Stalls a WebTransport `CONNECT` stream until `--max-time` | `GOAWAY` at once, or five seconds later if `WT_DRAIN_SESSION` is what is stalled; `CONNECTION_CLOSE` `H3_NO_ERROR` at six seconds, with no complete `WT_CLOSE_SESSION` before it |
| Stalls any stream, then meets a close of decision 2 on HTTP/3 or DNS over QUIC | The close without the clock moving |
| Receives or ignores `CONNECTION_CLOSE`, on any of the three | The exchange ends, and frees its `--max-connections` place, once the clock passes the closing state. Shutdown does not shorten it: the three servers cancel the flow loop only before serving starts |
| Sends no packet at all | QUIC's idle timeout, where either side sets one, discards the connection, and a waiting write ends with it |

Rejected:

- **One second from `--max-time`, with no drain.** It reads section 5 literally, but drops the draining WTH3 4.7
  describes, which ADR-0117 chose and which a test can exercise against a running server with a short `--max-time`.
  The few seconds more on a limit of 3600 are bounded.
- **A one-second timer on every QUIC `CONNECTION_CLOSE`.** No client behaviour holds one. A flow that stopped sending
  would still hold the exchange, because the flow loop sends under the same lock with no timer.
- **Counting a refusal written only once it is acknowledged.** A TCP refusal counts when the transport takes it, and
  the closing state already repeats a lost `CONNECTION_CLOSE`.
- **Closing the whole connection when a data limit's close misses its second.** A connection holds up to 16 sessions
  (ADR-0117 decision 5), and one session's limit is not the others'.

## Amendment 5 (BL-2207, 2026-11-28): the `FIN` answering a WebTransport client's own close has the one second too

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"), while building amendment 4, which
`WebTransportSession` now does. `webtransport` is judged by its specification (ADR-0083); nothing was measured from
upstream curl, which does not have the scheme.

Amendment 4's decision 5 keeps every frame whole: no write on a `CONNECT` stream is queued behind part of another's.
The `FIN` with which the server answers the client's `WT_CLOSE_SESSION` or `FIN` (ADR-0117 decision 6) waits for no
credit of its own, but it now waits for a write already begun on the stream, a flow-control capsule for example. A
client that closes its session and grants no more credit would hold the session, and its place under the connection's
session limit, until `--max-time`.

**Decision.** That `FIN` has section 5's one second, timed on `context.TimeProvider` from the moment the client's `FIN`
has arrived, and covering the bytes queued ahead. Past it the server notes that in the exchange log and resets its
half of the `CONNECT` stream, `RESET_STREAM` `WT_SESSION_GONE`, the code it answers a client's reset of that stream
with. The client's half has ended, so there is no `STOP_SENDING`. The connection stays open. As for a data limit's
close, a shutdown drain leaves it its second, and a connection that fails outside a drain ends it at once with nothing
written.

For a stand-in, a test that closes a session whose `CONNECT` stream is stalled advances its clock by one second and
sees the reset.

Rejected: **cutting the begun write off and sending the `FIN` at once**, which leaves the client part of a frame ahead
of the `FIN`, a malformed stream (RFC 9114 section 7.1), where a reset says plainly that the stream was abandoned; and
**no deadline**, which leaves a session a client has already ended counting against its connection for an hour.

## Amendment 6 (BL-2158, 2026-11-28): one head clock covers an implicit-TLS handshake and the first head

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"). What it says of the code comes
from reading it on 2026-11-28; nothing was run, and nothing of upstream curl's was measured for it. The choice rests
on sections 1 and 4 and on what a test needs of a stand-in, not on a measured curl behaviour: curl's own time limits
bound curl's side and set no rule for the server's. The default stays 30 s, and no new reply is added: a server whose
first head runs out of time answers as it does for a head timeout now, sooner after a slow handshake.

### What the code does at the time of this amendment

- `ServingEngine.CompleteImplicitHandshakeAsync` times the handshake of a listen URL that is TLS from the first byte
  with a whole head timeout of its own. The protocol server then starts another whole one for the first head, so a
  peer may take close to twice `--head-timeout`. So do `CrlfLineReader` (SMTP, IMAP, POP3),
  `HttpConnectionReader.ReadNextRequestHeadAsync` (HTTP/1.x, RTSP, WebSocket and the servers on `Surl.HttpServing`),
  the HTTP/2 preface read of the HTTP server and the HTTP proxy, and the FTP, LDAP, Gopher, MQTT, SMB, Kafka,
  Redis, STOMP, AMQP 0-9-1, AMQP 1.0, MQTT 5 and XMPP servers. XMPP's login deadline of twice the head timeout
  also starts after the handshake.
- On a cleartext connection the HTTP server's preface read and its HTTP/1.x head are two whole clocks
  ([ADR-0090](ADR-0090-how-the-http-2-prior-knowledge-connection-reads-ends-and-answers.md) decision 1).
- The gRPC server and `Surl.Composition`'s DNS over HTTPS on HTTP/2 read the preface with no head timeout at all.
- The upgrades after `STARTTLS` (SMTP, IMAP), `STLS` (POP3), `AUTH TLS` and on a protected data connection (FTP),
  and `StartTLS` (LDAP) take the exchange's cancellation alone, so only the idle timeout and the maximum exchange
  duration bound them, against section 4. XMPP, AMQP 1.0 and NATS run their upgrades inside a head clock.

### Decision

1. **One head clock for a new connection.** On a connection exchange the clock starts when the serving engine begins
   to serve the connection: once it is past the connection limits and any `accept`-stage delay fault has ended, before
   an implicit TLS handshake and, on a cleartext listen URL, before the server sees the connection. It covers the
   handshake, whatever a server reads to choose how to read the first head (the HTTP/2 preface), and the first head.
   A connection whose first head is not complete one `--head-timeout` after the clock started has hit the limit,
   however the time was divided. What a complete first head is stays as section 1 and each protocol's ADR say. Where
   a protocol's ADR runs its head timeout "from accept" further, to a finished login for example, the same start
   applies, and so it does to XMPP's login deadline of twice the head timeout.
2. **Later heads do not change.** On a kept-alive connection, and between commands, each head or line keeps a whole
   head timeout from where it starts now. `ExchangeLimits.HeadTimeout` is never reduced to carry elapsed time.
3. **How the elapsed time reaches the server.** `ExchangeContext` gains, in `Surl.Protocol.Abstractions`:
   - `long? FirstHeadClockStartTimestamp`, an init-only property: the `TimeProvider.GetTimestamp()` value at which
     the clock of decision 1 started, `null` by default;
   - `TimeSpan GetFirstHeadTimeLeft()`: `Timeout.InfiniteTimeSpan` when the head timeout is that; the whole head
     timeout when the property is `null`; otherwise the head timeout less
     `TimeProvider.GetElapsedTime(FirstHeadClockStartTimestamp)`, and never less than zero.

   The engine sets the property on every connection exchange and keeps its own handshake clock, which starts at the
   same moment. A server times its first head with `GetFirstHeadTimeLeft()` and every later one with
   `Limits.HeadTimeout`. Both members are additions, so no existing caller or implementation breaks, and a server
   handed a context without the property times its first head as before. A test's `TimeProvider` must move
   `GetTimestamp` with its timers.
4. **An in-protocol upgrade has a head timeout of its own.** After the server writes its go-ahead to `STARTTLS`,
   `STLS`, `AUTH TLS` or LDAP `StartTLS`, the handshake has one whole head timeout on `context.TimeProvider`,
   starting when the server calls `UpgradeToTlsAsync`. Past it the server notes that in the exchange log and ends
   the exchange with nothing more written and no reset. The next command is timed as any later one, from its first
   byte. The handshake of a protected FTP data connection has the same bound, from its own call; past it the data
   connection is closed, not reset (section 5), and the transfer is answered `425`, the reply a failed handshake
   gets. An upgrade already inside a head clock stays as it is: XMPP's, from `<proceed/>` to the new stream header
   ([ADR-0114](ADR-0114-how-the-xmpp-server-answers-xmpp-and-xmpps.md)), and AMQP 1.0's and NATS's, inside the first
   head's clock.
5. **What times its first head otherwise, and stays so.**

   | Where | Rule |
   | --- | --- |
   | QUIC: HTTP/3, WebTransport, DNS over QUIC | [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) decision 7: the handshake has one head timeout from the first datagram; each HTTP/3 request stream's `HEADERS` has its own from its first byte; a DNS over QUIC query has none. A connection whose handshake is complete and which sends no request is bounded by the idle timeouts and `--max-time`. The engine sets no start on a datagram exchange |
   | HTTP/2 over TCP | [ADR-0081](ADR-0081-how-surl-serves-http-2.md) decision 5: the clock of decision 1 ends with the preface; each header block, the first included, has its own from its `HEADERS` frame |
   | DNS over TCP and TLS | [ADR-0092](ADR-0092-how-the-dns-server-answers-dns-and-its-encrypted-transports.md): the handshake has the engine's clock; each message, the first included, has its own from its first byte |
   | SOCKS | [ADR-0121](ADR-0121-how-surl-serves-socks4-socks4a-socks5-and-socks5h.md) decision 6: from the connection's first byte |
   | DTLS (`coaps`) | [ADR-0087](ADR-0087-how-surls-dtls-1-2-server-handshakes-for-coaps.md) decision 9: the handshake alone |
   | TELNET | Section 1: no head timeout |

This replaces, in [ADR-0050](ADR-0050-the-mail-store-and-the-line-machinery-the-mail-servers-share.md) decision 8, the
accepted "difference from 'at accept' of the handshake's length"; in ADR-0090 decision 1, the up to two head timeouts
of an HTTP/1.x request whose first bytes match the preface; and in
[ADR-0019](ADR-0019-how-the-http-server-enforces-the-hardening-limits.md) decision 2, the timing of the first head
from the start of `ServeAsync`. NFR-012's "TLS handshake included" is read with this amendment.

### What a test sees (stand-in)

With `--head-timeout` T and an `accept`-stage delay fault of D, every time on the instance's `TimeProvider`, once
this amendment is built, and but for the protocols decision 5 lists:

| The client | Is cut off |
| --- | --- |
| Never finishes an implicit TLS handshake | At D + T |
| Finishes it before D + T and sends no complete first head | At D + T, answered as section 5 and the protocol's ADR say |
| Sends no complete first head on a cleartext connection | At D + T, answered the same way |
| Stalls the handshake after `STARTTLS`, `STLS`, `AUTH TLS` or `StartTLS` | T after the server calls the upgrade |

A command-stage delay is unchanged (ADR-0141).

### Rejected

- **Amend sections 1 and 4 to two clocks.** No code would change for implicit TLS, but the slow-sender bound would
  stay close to twice the option's value, a test could not say when a connection is dropped (between T and 2T, by how
  long the handshake took), and ADR-0093, ADR-0105 to ADR-0107, ADR-0112 to ADR-0114 and ADR-0118, which run a clock
  from accept, would each have to be amended.
- **The engine shortens `Limits.HeadTimeout`.** Every later head on the connection would be shortened too.
- **The engine passes the time the handshake took as a duration.** It misses what a server spends before its first
  head clock, so the preface and the HTTP/1.x head would stay two clocks.
- **The engine passes a `CancellationToken` that fires at the deadline.** `CrlfLineReader` and `FtpLineReader` take
  durations, and the SSH server stops its head clock after login with `CancelAfter`, which would not stop a linked
  token.
- **A `DateTimeOffset` start read from `GetUtcNow`.** A wall clock can be stepped while the exchange runs;
  `GetTimestamp` is the `TimeProvider`'s clock for elapsed time.
- **Leave in-protocol upgrades to the idle timeout.** Section 4 already puts the handshake inside the head timeout,
  and a test that sets a short `--head-timeout` would wait 120 s for a stalled `STARTTLS`.
- **One connection clock on QUIC too, up to the first request.** No clock runs there between the handshake and a
  request stream's first byte, so this would be a new limit with its own close on three servers, not elapsed time
  carried over. A request can arrive on any of many streams, and ADR-0082 times each.

### Tasks that build it

| Task | Where | What it builds |
| --- | --- | --- |
| BL-2245 | `Surl.Protocol.Abstractions` | The two members of decision 3 |
| BL-2246 | `Surl.Core` | The engine sets the start (decisions 1 and 3) |
| BL-2247 | `Surl.HttpMessage` | The first HTTP/1.x and RTSP head takes the time left |
| BL-2248 | `Surl.Protocol.Http` | The preface takes the time left |
| BL-2249 | `Surl.Protocol.HttpProxy` | The preface takes the time left |
| BL-2250 | `Surl.Extended.Protocol.Grpc` | The preface is bounded by the time left |
| BL-2251 | `Surl.Composition` | The DNS over HTTPS preface is bounded by the time left |
| BL-2252 | `Surl.LineProtocol` | `CrlfLineReader` takes the first line's time |
| BL-2253 | `Surl.Protocol.Smtp` | The first line; the `STARTTLS` handshake |
| BL-2254 | `Surl.Protocol.Imap` | The first line; the `STARTTLS` handshake |
| BL-2255 | `Surl.Protocol.Pop3` | The first line; the `STLS` handshake |
| BL-2256 | `Surl.Protocol.Ftp` | The first line; the `AUTH TLS` and data-connection handshakes |
| BL-2231 | `Surl.Protocol.Ldap` | The first message; the `StartTLS` handshake |
| BL-2232 | `Surl.Protocol.Gopher` | The selector line |
| BL-2233 | `Surl.Protocol.Mqtt` | The first packet |
| BL-2234 | `Surl.Protocol.Smb` | The negotiate |
| BL-2235 | `Surl.Extended.Protocol.Kafka` | The first request and the login |
| BL-2236 | `Surl.Extended.Protocol.Redis` | The first command |
| BL-2237 | `Surl.Extended.Protocol.Stomp` | `CONNECT` |
| BL-2238 | `Surl.Extended.Protocol.Amqp0` | Up to `connection.open-ok` |
| BL-2239 | `Surl.Extended.Protocol.Amqp1` | Up to `open` |
| BL-2240 | `Surl.Extended.Protocol.Mqtt5` | Up to `CONNACK`, `mqtt5+ws` included |
| BL-2241 | `Surl.Extended.Protocol.Xmpp` | The first stream header and the login deadline |
| BL-2242 | `Surl.Cli` | `--aihelp` and the manual say what the head timeout covers |
| BL-2243 | `Documentation/Product` | NFR-012 re-stated from the code |

## Amendment 7 (BL-2206, 2026-11-29): section 5's write deadline on an HTTP/2 stream

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"). No upstream curl behaviour was
measured for it and no byte `surl` sends changed: it says when the server stops trying to send one.

### Decision

1. **A limit's refusal on a stream has the one second.** It starts when the refusal is written, on the exchange's
   `TimeProvider`, and covers the header block, the `DATA`, the wait for the client's flow-control windows, and the
   `RST_STREAM` `NO_ERROR` that follows when the client's half is still open.
2. **Past it the whole connection closes.** Every stream is cut off, nothing more is written, no `GOAWAY` either,
   writes are not completed and the connection is not aborted: the engine's dispose closes it. A note in the exchange
   log names the stream and the status.
3. **In the HTTP server the limit's refusal on a stream is the `413`** of an upload past a size limit, a store that an
   `out-of-space` fault rule reports full included. A fault rule's chosen error is no limit's answer, whatever its
   status, as on the HTTP proxy. A refusal that is no limit's (`401`, `403`, `405` and the like) has no deadline of
   its own on a stream: unlike HTTP/1.x, where the deadline covers every refusal because each closes the connection,
   an HTTP/2 connection carries on after it, and the idle timeout and maximum duration bound it.
4. **Where it lives.** `Http2RequestStream.TryWriteLimitRefusalAsync` in `Surl.Http2` times the write and abandons
   the connection, so another server's stream handler gets the same close by writing its limit refusal through it.
   The HTTP server asks for it by `HttpAnswer.AsksForWriteDeadline`. The HTTP proxy keeps its own equivalent
   (`NoWritesOnceAbandonedConnection`).

For a stand-in, a test whose client stops reading or grants no window advances its clock by one second, and the
exchange ends.

### Rejected

- **Reset only the stream and keep the connection.** A write stalled on a connection holds the one frame writer every
  stream shares, so the `RST_STREAM` could not be sent either; and section 5 closes the connection at a limit.
- **`GOAWAY` after the missed deadline.** It would wait on the same stalled connection, or follow a cut frame.
- **The deadline on every refusal on a stream.** A client slow to take a `401` it is about to answer with a login
  would lose every other transfer on the connection, for no limit.

## Amendment 8 (BL-2274, 2026-11-29): a limit during an in-protocol TLS upgrade writes nothing

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"). No upstream curl behaviour was
measured for it. Once a handshake has started, a real connection cannot send the farewell this drops. A limit that
fires after the go-ahead and before the handshake starts finds the connection still writable, but the client has been
told to start TLS, so nothing is written there either.

### Decision

1. **No farewell.** When the idle timeout or the maximum exchange duration cancels an exchange while its in-protocol
   TLS upgrade runs, the protocol's limit reply (section 5's table, and ADR-0059 decision 2) is not tried: a
   cancelled handshake leaves the connection unusable (`IConnection.UpgradeToTlsAsync`).
2. **A graceful end.** The server notes in the exchange log that a limit ended the exchange during the handshake and
   returns without throwing. Nothing more is written, and the connection is not aborted: the engine's dispose closes
   it.
3. **Shutdown is unchanged** (ADR-0059 decision 4): the cancellation leaves `ServeAsync` and the server writes no
   note.

`Surl.Protocol.Smtp` does this for `STARTTLS` (BL-2274), in place of the `421 4.4.2 surl Timeout, closing` of
ADR-0053 decision 7. BL-2275 (IMAP `STARTTLS`) and BL-2268 (LDAP `StartTLS`) are filed to do the same; the other
in-protocol upgrades were not examined for this amendment.

### Rejected

- **Try the `421` and swallow the `IOException`.** The log would claim a reply no client could receive, and the catch
  would also hide a write that failed for another reason.
- **Leave the limit unarmed during the handshake.** The head timeout bounds the handshake, but may be turned off or
  be longer than the maximum exchange duration, which must still hold.

## Amendment 9 (BL-2145, 2026-12-02): which version numbers a peer may be sent

**Decided by Claude under Stewart's delegation** (root `CLAUDE.md`, "Decisions"). No upstream curl behaviour was
measured for it: the question is what surl sends, not what curl does. `Protocols/` and `Foundation/` were searched
for every version a peer is sent; decision 2's table is what that found.

Section 3's "no version number in a banner" has one purpose: a peer learns nothing it could use to pick an exploit
for surl, .NET or the host. It was written before the extended servers, whose protocols make a client read a version
field before it connects. Read to the letter it forbids those fields, and a stand-in that omits them fails the client
library in the test it stands in for.

### Decision

1. **Never sent, as section 3 says:** surl's own version, .NET's version, the operating system's version, and any
   other number that changes with a surl build. Banners stay `surl` (`Server: surl`, `SSH-2.0-surl`, the FTP `220`).
2. **A peer may be sent a version that names the protocol or product semantics surl follows, when it is a constant
   in the source that no build changes.** It tells a peer which dialect to speak, not what runs the server:

   | Server | What is sent | Constant |
   | --- | --- | --- |
   | NATS | `INFO` `version` | `NatsInfo.ServedVersion`, `2.10.0` (ADR-0113) |
   | Redis | `HELLO` `version` | `RedisConnectionCommands.ReportedVersion`, `7.4.0` (ADR-0106 decision 0) |
   | Azure Storage | `x-ms-version` | the service API version, `2025-01-05` (ADR-0083) |
   | Kafka, STOMP, SignalR, MCP `protocolVersion`, SSH, TLS, HTTP | the protocol version negotiated or answered | fixed by each protocol's specification |

3. **The MCP `serverInfo.version` is the one exception to decision 1, and it is surl's informational version**
   (ADR-0111; ADR-0103 for `surl-mcp`; `McpServerIdentity`). The MCP specification makes `Implementation.version`
   a required field, and an agent's client records it to tell one build from another. Only the `mcp`, `mcps` and
   `mcp-stdio` servers and `surl-mcp` send it; the first three are extended servers, off with `SURL_EXTENSIONS=0`,
   and the last speaks on standard input and output, not to a network peer.
4. **A new server that sends a version adds a row to decision 2's table in the same change.** Only MCP may send a
   number that changes with a build.

### Rejected

- **Send a fixed `serverInfo.version` from the MCP servers too.** It would keep decision 1 without an exception, but
  an agent debugging a test could no longer tell which surl answered, which is the field's one use, and the exposure
  is limited to servers an operator turns on. If the stricter rule is wanted, the change is one constant in
  `McpServerIdentity`; nothing else here depends on the exception.
- **Strip `version` from the NATS `INFO` and Redis `HELLO`.** NATS client libraries read it to choose features and
  Redis clients read it from `HELLO`; omitting it fails or degrades the test using surl as a stand-in. A constant that
  is not surl's reveals nothing about surl.
- **Keep the sentence as written and treat the fields as breaches to fix.** Every server above would lose a field its
  protocol requires, to defend against nothing the constants disclose.

## Amendment 10 (BL-3087, 2026-12-30): the HTTP directory index

Decided by Claude under Stewart's delegation. Section 2 lists an HTTP directory index among what `--list-directories`
turns on. It is this, for the `http` and `https` servers over HTTP/1.x, HTTP/2 and HTTP/3, after the login, the fault
rules and the routes, as a file is:

1. A `GET` or `HEAD` of a directory whose path ends in `/` is answered `200` with `Date`, `Server`,
   `Content-Type: text/html; charset=utf-8` and `Content-Length`; a `HEAD` has no body. No `ETag`, no `Last-Modified`,
   and no condition or `Range` is read.
2. The body is UTF-8 with LF line ends: `<!DOCTYPE html>`, a head with `<meta charset="utf-8">` and the title `Index`,
   then one `<li><a href="…">…</a></li>` per entry in a `<ul>`, in ADR-0009's ordinal order, a directory's name ending
   in `/`. It holds no path, size or time, and no link to the parent.
3. A name is untrusted. The `href` is the name percent-encoded as UTF-8, every character but RFC 3986's unreserved ones,
   so a `:` is never read as a scheme; the link text is the name with `&`, `<`, `>`, `"` and `'` as references. The path
   the client sent is not echoed.
4. A directory named without the slash is answered `301 Moved Permanently` with `Content-Length: 0` and a relative
   `Location`: the last segment, decoded and encoded again, then `/`. Being relative it can never name another
   authority, and it is what makes the index's relative links resolve. The query is dropped. Pinned upstream curl
   8.21.0 follows it under `-L` (recorded, `Fixtures/directory-redirect-followed`).
5. What the index holds is what the content store lists to the caller: ADR-0009's rules, hidden dot-files and links,
   the `.surl` folder and unreadable shares included. A directory that cannot be read is the `404`.
6. Without the option both forms are the `404` a missing path gets. A directory a `--vary` rule chose (ADR-0226) is the
   `404` too, since the client did not name it.

Rejected: sizes and times in the index (nothing a test needs from them that `HEAD` of the file does not give, and they
make the bytes depend on the disk), and a plain-text list (a browser and `wget -r` follow links).

## Amendment 11 (BL-3109, 2026-12-30): links a peer makes

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-30, in BL-3109. Section 2 gains
one exposure, decided and not yet built: links a peer makes are **off**, and `--allow-peer-links` turns them on, with a
warning. They are records of the content store, never links on the host, their targets are request paths, and every use
is judged as a request for the target by the same caller, so they widen no other row of the table. `--follow-symlinks`
is unchanged. [ADR-0242](ADR-0242-links-a-peer-makes-are-kept-in-the-content-store.md) is the record.
