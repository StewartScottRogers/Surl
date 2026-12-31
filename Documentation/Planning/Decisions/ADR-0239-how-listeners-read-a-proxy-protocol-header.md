# ADR-0239: How listeners read a PROXY protocol header

- **Status:** Accepted. Decided by Claude under Stewart's delegation. Not built at the time of the decision.
- **Date:** 2026-12-30
- **Task:** BL-3119 (part of BL-3088)
- **Builds on:** ADR-0003, ADR-0006, ADR-0010, ADR-0021, ADR-0052, ADR-0124, ADR-0141

## Context

`curl --haproxy-protocol` and `--haproxy-clientip` send a PROXY protocol header, and `surl` takes it as part of the
protocol, so the transfer fails. A load balancer in front of a real server sends the same header. The format is
HAProxy's, https://www.haproxy.org/download/3.0/doc/proxy-protocol.txt. Its receiver rules: the header is not guessed
at, nothing is processed before a complete valid one, an invalid one aborts the connection, and only trusted proxies
should be able to reach such a listener.

### Measured

Pinned upstream curl 8.21.0 (Git for Windows, `win-x64` reference build) with `Record-CurlExchange.ps1`, loopback,
2026-12-30. curl sends version 1 only. Each line ends `\r\n`; the ports are the connection's own.

| Run | Bytes curl sends first |
| --- | --- |
| `--haproxy-protocol`, `http://127.0.0.1` | `PROXY TCP4 127.0.0.1 127.0.0.1 64599 18219` |
| `--haproxy-protocol`, `http://[::1]` | `PROXY TCP6 ::1 ::1 64605 18219` |
| `--haproxy-clientip 192.0.2.1` | `PROXY TCP4 192.0.2.1 192.0.2.1 64601 18219` (both addresses replaced) |
| `--haproxy-clientip 2001:db8::1`, to `127.0.0.1` | `PROXY TCP6 2001:db8::1 2001:db8::1 64602 18219` |
| `--haproxy-clientip not-an-address` | `PROXY TCP6 not-an-address not-an-address 64603 18219` (sent unchecked) |
| `--haproxy-clientip` of 120 `a`s | a line far past 107 bytes (sent unchecked) |
| `--haproxy-clientip ""` | nothing: curl exits 2 |
| `--unix-socket`, with or without `--haproxy-clientip` | `PROXY UNKNOWN` |

Where the header goes:

- **Once per connection**: a second request on a kept connection has none.
- **Before TLS**: `https://` sends it, then the `ClientHello`. `-x https://` (an HTTPS proxy) does the same.
- **`-x http://`**: first on the connection to the proxy.
- **`-p -x http://`, `--socks4`, `--socks5`**: after the `CONNECT` or SOCKS handshake, inside the tunnel. It is meant
  for the origin, not for the proxy.
- **FTP**: first on the control connection, before `USER`. Also first on a **passive** data connection
  (`--haproxy-clientip` included), where an upload arrived as `PROXY TCP4 ... 61663 61660\r\nabc\r\n`. An **active**
  data connection (`--ftp-port -`) carried no header. FTPS data connections were not measured at the decision; measured
  2026-12-30 (BL-3191, the same build, `-Ftp -FtpProxyProtocol`): with `ftps://` and with `--ssl-reqd`, upload and
  download, curl sends the line in the clear first on the passive data connection, then the data TLS handshake.
- **SMTP**: before `EHLO`. curl sends it without waiting for anything from the server.
- **`--http3-only`**: only QUIC datagrams. No header. **TFTP**: curl exits 55 and sends nothing.

## Decision

### 1. The option

`--haproxy-protocol`, curl's name: curl sends the header, `surl` reads it. A negatable flag, **off by default**, in the
`security` and `testing` help categories. `Surl.Api` has `SurlServerOptions.HaproxyProtocol`. There is no
`--haproxy-clientip`: claiming an address is the client's part.

With it on, `surl` writes this warning at start, from the info level up:

`surl: warning: --haproxy-protocol: the client address each connection claims in its PROXY protocol header is believed; let only your proxy reach these listeners`

**Once on, the header is required.** A connection that does not start with a valid one is closed. `surl` never guesses.

### 2. Which listen URLs it covers

| Listen URL or connection | Header read | Why |
| --- | --- | --- |
| Every connection listener: plain TCP and implicit TLS | Yes, before TLS and before the server speaks | Where curl and a proxy put it |
| HTTP and HTTPS proxy, SOCKS (`-x`, or a `socks*` listen URL) | Yes, the same | One rule for every listener. So `-p` and `--socks*` with `--haproxy-protocol`, whose header is for the origin, fail against a `surl` proxy that has the option on. With it off the proxy relays the header untouched; an origin that reads it runs as its own instance |
| Unix socket, named pipe, VM socket | Yes, the same | A proxy forwards over these too. curl sends `UNKNOWN` over a Unix socket |
| Passive FTP and FTPS data connections | Yes, before data TLS | curl sends it there (measured); unread, it is written into the uploaded file |
| Active FTP data connections (`surl` dials) | No | curl sends none, and the dialler is not the receiver |
| Datagram listeners: TFTP, CoAP, DNS, WireGuard | No | curl sends none: TFTP fails in curl itself, and the rest have no curl client to judge version 2 by |
| QUIC: HTTP/3, WebTransport, MASQUE, DNS over QUIC | No | curl 8.21.0 sends none over QUIC. An `https` URL with `--http3` requires it on TCP only |
| The control listener (`--control`) | Never | It admits loopback peers only, and a claimed address must not reach that check |

Datagram support can be added later without changing the option's meaning on connections.

### 3. What is accepted

The reader consumes the header's bytes and **not one byte more**.

**Version 1.** `PROXY ` then `TCP4`, `TCP6` or `UNKNOWN`, ending in CRLF within 107 bytes, the CRLF included.

- `TCP4` and `TCP6`: exactly source address, destination address, source port and destination port, single spaces.
  A `TCP4` address is four decimal numbers 0 to 255 with no leading zero. A `TCP6` address is an IPv6 address with no
  zone. Both addresses are of the declared family. A port is 0 to 65535 in decimal with no sign or leading zero.
- `UNKNOWN`: whatever follows, up to the CRLF, is ignored.

**Version 2.** The 12-byte signature `\r\n\r\n\0\r\nQUIT\n`; version 2; command `LOCAL` (0) or `PROXY` (1); family and
protocol; a 2-byte length, **at most 4096**; that many bytes.

- `PROXY` with `TCP over IPv4` (`0x11`) or `TCP over IPv6` (`0x21`): the address block, then TLVs, which are skipped.
  A CRC32c TLV is not verified, which the specification allows a receiver that does not support it.
- `PROXY` with `0x00`, `0x12`, `0x22`, `0x31` or `0x32` (unspecified, datagram, Unix): accepted, the addresses ignored.
- `LOCAL`: accepted, the whole block ignored.

`UNKNOWN`, `LOCAL` and the ignored families keep the connection's own addresses.

**Refused** (aborted, nothing sent, no exchange):

| Case | Reason on the event and in the log |
| --- | --- |
| The first bytes are neither signature, or the peer closes before sending any | `proxy-header-missing` |
| Over-long, truncated by a close, or any rule above broken, curl's `not-an-address` included | `proxy-header-malformed` |
| The header is not complete within the head timeout | `proxy-header-timeout` |

The head timeout (`--head-timeout`, ADR-0006), on the injected `TimeProvider`, bounds the header on a clock of its own
started when the connection is admitted. The exchange's first head clock starts after it, as today (ADR-0006,
amendment 6). The idle timeout, `--max-time` and shutdown cancel the read as they do any other. No refusal quotes a
byte the peer sent. A server that speaks first (FTP, SMTP) sends no greeting until the header has arrived, so a client
without one waits until the timeout.

### 4. What the claimed address changes

**With the option on, the claimed address is whatever the peer says.** Anything that can reach the listener can claim
any address, `127.0.0.1` included. It is a label, never proof of where a connection comes from. So:

| Used for | Address |
| --- | --- |
| `ExchangeContext.RemoteEndPoint` and `IConnection.RemoteEndPoint`: what servers see (SMTP's `Received` field, NATS `client_ip`, Kafka's host) | Claimed |
| The exchange log | Claimed, and one note names both: `PROXY protocol v1 header from <transport>: client <claimed>.` |
| `ExchangeStartedEvent.Client` | Claimed, with a new member `TransportClient` naming the real peer, written only when a header claimed an address |
| An Azure shared access signature's `sip` range | Claimed, so it can be tested behind a proxy. **A peer can satisfy any `sip` restriction by claiming an address inside it** |
| `--max-connections` and `--max-connections-per-address` | **Transport** |
| FTP's data connection checks (passive peer, `PORT` and `EPRT` target) | **Transport** (`ExchangeContext.TransportRemoteEndPoint`, new) |
| Connection-limit refusals and header refusals in the log and events | Transport |
| Logins, login delays, TLS-SRP, client certificates | Neither: none depends on an address |
| Fault rules | Neither: no rule has an address scope |

- **Per-address limit.** It is counted at accept, before any byte, against the real peer. A client cannot get round it
  by claiming a new address each time, nor use up another address's allowance, and a peer that stalls in the header is
  counted while it does. Behind a real proxy every client shares the proxy's one count, so raise
  `--max-connections-per-address`.
- **Login delays** are per attempt and not keyed by address, so a claimed address evades nothing. A limit or lockout by
  address added later must use the transport address.
- **Logs.** A claimed address can be forged, so the transport note is what says who connected. The address is parsed
  and written from the parsed value, never from the peer's text, so it cannot forge a log line.
- **FTP** data checks keep the real peer, or a claimed address would make `surl` dial a third party (RFC 2577's bounce
  attack). `PORT` naming the claimed address is therefore refused; curl names its real one.

### 5. What an exchange and the event stream carry

A good header is read before the exchange opens, so the exchange is created with the claimed address and
`ExchangeStartedEvent` carries it. The header's bytes reach no server, trace dump or `ExchangeBytesEvent`, and version
2 TLVs are dropped. An `accept`-stage fault acts after the header: "before any byte" means before any protocol byte.

A refused header publishes `PeerRefusedEvent` (listen URL, scheme, transport peer, reason from section 3) and one note
outside any exchange. A test sees: with `--haproxy-clientip 192.0.2.1`, an `exchange_started` whose `Client` is
`192.0.2.1:<port>` and whose `TransportClient` is loopback; with no header, one `peer_refused`.

On a passive data connection the header is read within the data connection's timeout, its address is noted in the log
and used for nothing, and a missing or bad one closes the data connection, answered `425`.

## Consequences

- `--haproxy-protocol` and `--haproxy-clientip` work against `surl`, and a test can act as a proxied client with any
  source address.
- The option is per instance, not per listen URL, and trusts every peer that can reach its listeners. There is no list
  of trusted proxy addresses; the bind address and the network are the access filter the specification asks for.
- BL-3120 reads the header, BL-3121 wires it into the engine, BL-3122 adds the option, BL-3098 composes it and BL-3099
  proves it. The passive data connection header and the transport address for FTP are a further task, filed by BL-3119,
  which BL-3098 waits for, so the option is never offered without them.
