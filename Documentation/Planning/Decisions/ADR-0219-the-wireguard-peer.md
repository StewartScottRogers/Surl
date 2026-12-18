# ADR-0219 — The WireGuard peer, and the user-space IP endpoint that serves the instance's servers inside the tunnel

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2703, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind C, the oracle,
  `SURL_EXTENSIONS`, the three hosts, the five stand-in answers),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md) (the extended servers),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3, [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md)
  (decision 6: keys and nonces are never seeded from `IIdentifierRandom`),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (a new event kind),
  [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md),
  [ADR-0004](ADR-0004-the-listener-seam-and-the-exchange-context.md) (the listener seam),
  [ADR-0215](ADR-0215-the-oblivious-http-relay-and-gateway.md) (the seed opt-in this ADR follows; its HPKE plans share
  `Surl.Cryptography.ChaCha20`, `Poly1305` and `Curve25519`).
- **Amends:** ADR-0002 decision 3's table (four rows; see decision 1).
- **Acted on by:** BL-2704 to BL-2714, and the six tasks this ADR files (decision 9).
- **Oracle:** the specifications, kind C under ADR-0210. Pinned upstream curl 8.21.0 has no `--wireguard` (ADR-0210's reading of
  `--help all` on 2026-12-11) and no URL scheme names a tunnel, so there is no upstream run at all, and this ADR pins no byte
  `surl` sends that upstream curl would send. The oracle is:
  - the WireGuard whitepaper (Donenfeld, "WireGuard: Next Generation Kernel Network Tunnel", the 2020-06-01 revision):
    section 2 (cryptokey routing), 5.1 and 5.2 (timers, rekeying), 5.3 (DoS mitigation, `under load`), 5.4.1 to 5.4.7
    (messages 1 to 4, `mac1`, `mac2`, cookies, replay), 6 (timers and limits);
  - the Noise Protocol Framework revision 34 (`Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s`);
  - RFC 7693 (BLAKE2s), RFC 2104 (HMAC), RFC 7748 (X25519), RFC 8439 (ChaCha20-Poly1305) and the XChaCha20 construction of
    `draft-irtf-cfrg-xchacha` (HChaCha20 then ChaCha20, for the cookie reply);
  - inside the tunnel RFC 791, RFC 792, RFC 768, RFC 1071, RFC 9293 and RFC 6298 (IPv4, ICMP, UDP, checksums, TCP,
    retransmission timer) and RFC 8200 and RFC 4443 (IPv6; Amendment 1).

  The Curl port is not evidence. Its own WireGuard client (its ADR-1117, ADR-1121, ADR-1136, ADR-1159, ADR-1161) was read for what a
  real client sends - an IPv4 or IPv6 interface address, a TCP connection per transfer, DNS over TCP to the tunnel's DNS server,
  an MSS from the tunnel MTU 1420 - and for code to copy where it saves work; code is not a verdict.

## Context

curl's user-space `--wireguard` (the Curl port's option) opens a WireGuard session to a peer, then speaks IP inside it: a TCP
connection to an address the peer answers for. For `surl` to be that peer, it must do three jobs no server has done: answer a
Noise handshake and carry encrypted transport data on UDP; read and write IP packets; and give the instance's own servers
(`http` first) a TCP connection that arrived inside the tunnel, as if a socket had accepted it. The first job is cryptography
and a datagram server. The second is the hard one: a hand-built user-space TCP, because the BCL has no way to feed raw IP
packets to a `Socket` without a TUN device and administrator rights, and no stand-in may need either.

Two facts shape the answer. First, a test wants this to run on port 0, in memory, beside other instances (root `CLAUDE.md`,
"Surl is a stand-in for tests"), so a kernel TUN interface is ruled out and the whole stack is user space on the injected clock.
Second, WireGuard's contract is narrow: one peer is one static public key, one preshared key and a set of allowed inner
addresses (cryptokey routing, section 2), so the endpoint behind it can be small and exact.

## Decision

### 1. Placement and libraries (kind C, ADR-0210 decision 3)

Four new libraries, each with a `.UnitTests` twin held to the four quality gates, each hand-built from the BCL
(root `CLAUDE.md`, "Base class library only"; nothing is left out because the BCL has no primitive):

| Library | Folder | Holds | References |
| --- | --- | --- | --- |
| `Surl.Cryptography.Blake2s.UnitLibrary` | `Cryptography/` | BLAKE2s-256, keyed BLAKE2s-128 (`MAC`), HMAC-BLAKE2s, `KDF1` to `KDF3` | nothing |
| `Surl.Cryptography.Noise.UnitLibrary` | `Cryptography/` | `Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s` as WireGuard uses it: responder and initiator, the RFC 8439 AEAD, `TAI64N` | `Surl.Cryptography.Blake2s`, `Curve25519`, `ChaCha20`, `Poly1305` |
| `Surl.TunnelIp.UnitLibrary` | `Protocols/Proxy/` | the user-space IP endpoint (decision 4): IPv4, ICMP echo, UDP, passive TCP; the listener host of decision 5 | `Surl.Protocol.Abstractions` |
| `Surl.Extended.Protocol.WireGuard.UnitLibrary` | `Protocols/Proxy/` | the peer: messages 1 to 4, sessions, timers, cookies, routing | `Surl.Protocol.Abstractions`, `Surl.Cryptography.Noise`, `Surl.Cryptography.Blake2s`, `Surl.Cryptography.ChaCha20`, `Surl.Cryptography.Poly1305`, `Surl.TunnelIp` |

The first three are horizontal and ADR-0002 decision 3's table is amended for them (the fourth is a protocol server, not in the
table). `Surl.Cryptography.ChaCha20` gains HChaCha20 (the XChaCha20 cookie reply needs it; BL-2707). The RFC 8439 AEAD is written
inside `Surl.Cryptography.Noise` (about 40 lines over `ChaCha20.ApplyKeyStream` and `Poly1305`), not shared: `Surl.Cryptography.Hpke`
(ADR-0215) and `Surl.Tls13` have their own, and unifying the three is a later refactor, not this ADR's. A horizontal library never
references a protocol server; no original server references any of the four; only `Surl.Composition` references the WireGuard server.
`Surl.TunnelIp` is in `Protocols/Proxy/` because the MASQUE proxy's CONNECT-IP (ADR-0216) writes the same packets; reconciling the
two is that ADR's.

The server is an `IDatagramProtocolServer` (ADR-0004) on the extended listen scheme `wireguard` (`wireguard://0.0.0.0:51820/`),
default port 51820 (WireGuard's conventional port; `ExtendedSchemeDefaultPorts` row), isolated as ADR-0083 isolates every extended server.
`SURL_EXTENSIONS=0` leaves it uncomposed: the scheme is `UnsupportedProtocol` (1), as every extended scheme is, and the options of
decision 3 are refused as unknown (exit 2) without naming the switch.

### 2. The peer (the whitepaper, section 5.4)

- **Messages.** Type 1 initiation (148 bytes), type 2 response (92), type 3 cookie reply (64), type 4 transport data (16-byte header,
  counter, ciphertext, 16-byte tag). A datagram of another length or type, or a reserved field that is not zero, is dropped without an
  answer, as the whitepaper says (silence is the protocol's only refusal; there is no error message to send).
- **Handshake.** The responder checks `mac1` (key `HASH("mac1----" || static_public)`), decrypts the initiator's static key and
  looks it up among the allowed peers; an unknown key, a bad `mac1`, a timestamp not newer than the last one from that peer (the
  replay rule, section 5.1) and a failed AEAD each drop the initiation, publish the refusal event of decision 6, and send nothing.
  A valid initiation is answered with a type 2 response whose `mac1` is computed from the initiator's public key; the session's
  transport keys are then derived (`KDF2`) and the session is usable once the first data message from the initiator proves key
  confirmation (section 5.4.4, "the responder must wait").
- **Cookies.** `mac2` is checked only when the peer is under load. Under load is defined for the stand-in as: more than 16
  initiations accepted for processing in the last second on the injected clock, or the `wireguard` listener has a `refuse-login`
  fault rule of mode `cookie` (decision 6), so a test can reach the cookie path without a flood. An under-load initiation without a
  valid `mac2` is answered with a type 3 cookie reply (XChaCha20-Poly1305 over the cookie, key `HASH("cookie--" || static_public)`,
  the cookie secret rotating every 120 seconds on the clock); a retry carrying the right `mac2` is answered.
- **Transport.** Counter nonce with a sliding replay window of 2^13 bits (RFC 6479's layout), padding to a multiple of 16 for
  outgoing packets, an empty packet as keepalive. Limits and timers exactly as section 6: `REKEY_AFTER_MESSAGES` 2^60,
  `REJECT_AFTER_MESSAGES` 2^64 - 2^13 - 1, `REKEY_AFTER_TIME` 120 s, `REJECT_AFTER_TIME` 180 s, `REKEY_TIMEOUT` 5 s, `KEEPALIVE_TIMEOUT` 10 s,
  all read from the injected `TimeProvider`; never `Thread.Sleep`. The peer is a responder: it never starts a handshake, and it
  answers a rekey initiation by keeping the previous session until the next is confirmed (the whitepaper's three-session rule:
  previous, current, next).
- **Roaming.** The datagram listener opens one flow per remote endpoint (ADR-0004), so a roaming client is a new flow. Sessions are
  found by receiver index, not by flow, and a session sends on the flow of the last authenticated datagram it received.
- **Cryptokey routing (section 2).** An opened packet whose inner source address is not in the peer's allowed addresses is dropped
  (with the exception of `--wireguard-accept-any-peer`, decision 3). Packets leaving the stack are sent to the peer whose allowed
  addresses hold the destination.

### 3. The key and peer options (BL-2712)

Keys are base64 of 32 bytes, as `wg genkey` and `wg pubkey` write them. A private or preshared key is a secret: its option rows are
`ArgumentHoldsSecret`, key files are read through `ReadStartFile` and classified in `CommandLinePathMembers.cs`, and no diagnostic
echoes a key's bytes or value.

| Option | Meaning |
| --- | --- |
| `--wireguard-private-key <file>` | The peer's private key. Without it a key is generated (decision 8) and `wireguard public key: <base64>` is written on the status line, so a test or agent learns the key to hand its client. |
| `--wireguard-peer <public key>[,<client address>]` | One allowed client, repeatable (64). `<client address>` is the inner address the client uses, an IPv4 address (an IPv6 address is accepted too; Amendment 1). Omitted, the client's allowed addresses are every address. |
| `--wireguard-preshared-key <public key>=<file>` | The preshared key (`psk`) for that client, which must already be a `--wireguard-peer`. Absent, `psk` is 32 zero bytes, as the whitepaper says. |
| `--wireguard-address <address>` | The peer's own tunnel address. Default `10.77.0.1`. Loopback, unspecified, multicast and link-local addresses are refused. |
| `--wireguard-mtu <n>` | The tunnel MTU, 576 to 1500, default 1420 (wg-quick's). It fixes the MSS the stack offers (MTU less 40). |
| `--wireguard-accept-any-peer` | A loosening: any client key is accepted and its inner addresses are unchecked. Writes `warning: --wireguard-accept-any-peer lets any client open a tunnel` on standard error (a constant). |
| `--wireguard-seed <n>` | A loosening: decision 8. Writes its own constant warning. |

Refusals are exit 2 (`FailedInit`) with a message that names the option and never the key: a key that is not 32 bytes of base64, a
duplicate peer, a preshared key for a peer not listed, no `--wireguard-peer` and no `--wireguard-accept-any-peer` (a peer with
nobody it will talk to is a mistake, not a default), a tunnel address in use by another `--wireguard-peer`'s client address, an
option given without a `wireguard://` listen URL. An unreadable key file is `CouldNotReadFile`. No new `SurlExitCode` member.
The options and every cross-option rule have `-K` file lines of the same names and appear in the `wireguard` and `security`
`--aihelp` categories.

### 4. How IP packets reach surl's listeners: a hand-built user-space IP endpoint

**Decision: a minimal hand-built user-space IPv4 endpoint with passive TCP and UDP, in `Surl.TunnelIp`.** The alternatives
(decision "Alternatives considered") were a kernel TUN device, a socket-per-connection relay and a full TCP/IP stack; only the
first two avoid writing TCP, and both are ruled out. What the endpoint does and does not do:

- **One stack per instance, no state outside it.** `TunnelEndpoint` takes packets in (`Receive(ReadOnlySpan<byte>)`), hands packets
  out through a sink (`ITunnelPacketSink.Send(destination, packet)`), and takes the injected `TimeProvider` and `IIdentifierRandom`
  (initial sequence numbers; they are not secret under RFC 9293's ISN rule here, since the tunnel is already authenticated and
  encrypted, so `--random-seed` makes them repeatable). Nothing static.
- **Layers.** IPv4 headers (no options accepted, no fragment reassembly; More Fragments or a non-zero offset is dropped; RFC 791),
  header and pseudo-header checksums (RFC 1071), ICMP echo reply and destination-unreachable port-unreachable (RFC 792), UDP
  packets (RFC 768; datagram listeners on them shipped in BL-2790; Amendment 1), and passive TCP (RFC 9293 sections 3.5, 3.6, 3.8, 3.10).
- **TCP scope, passive only.** The stack never opens a connection. It does: the three-way handshake with the MSS option; in-order
  and out-of-order (within a 65,535-byte receive window, no window scaling) delivery; cumulative ACK; retransmission on RFC 6298's
  timer (1 s initial RTO, backoff doubling, Karn's rule, clamp 1 s to 60 s), reset after 15 retransmissions; the peer's window,
  with a zero-window persist probe; FIN in both directions with TIME-WAIT of 2 minutes on the injected clock (so a repeated source
  port does not collide); RST to a SYN for a port nobody listens on, and to a segment for no connection. It does not do: congestion
  control (the tunnel is a test link), SACK, timestamps, window scaling, Nagle or delayed ACK, urgent data, or simultaneous open.
  Each omission is a documented limit in the library's `CLAUDE.md`.
- **A connection is an `IConnection`.** The stack gives a composed server what a socket would: `ReadAsync` returns in-order bytes
  and 0 after the peer's FIN, `WriteAsync` queues bytes within the peer's window, `CompleteWritesAsync` sends FIN, `Abort` sends RST,
  `RemoteEndPoint` is the client's inner address and port, `LocalEndPoint` the tunnel address and port. `UpgradeToTlsAsync` is
  supplied by an injected upgrader (decision 5, TLS).
- **Tested with no network.** The endpoint is driven by hand-written packets from the RFCs and a manual `TimeProvider`: the unit
  tests assert segments on the wire (flags, sequence and acknowledgement numbers, window, checksums), the retransmission schedule,
  the persist timer, and recovery from a dropped, duplicated or reordered segment. The server's tests use the library's own
  initiator side (BL-2705) to put a whole HTTP fetch through the stack with a lossy sink.

### 5. How tunnel connections reach the composed servers: the peer is a listener source

No protocol server changes. `Surl.Composition` already starts each server from a listen URL through an `IListenerFactory`
(ADR-0004). The peer exposes an `IListenerFactory` of its own, `TunnelListenerFactory`, whose
`StartConnectionListenerAsync` and `StartDatagramListenerAsync` bind a port on the tunnel endpoint instead of a socket.
The rule is by address, which a test or agent can read off the command line:

- A listen URL **whose host is the peer's tunnel address** (`--wireguard-address`, default `10.77.0.1`) is started inside the tunnel,
  by the peer's factory. Every other listen URL is started through the socket factory as today. So
  `surl wireguard://0.0.0.0:51820/ http://10.77.0.1:80/ http://127.0.0.1:8080/` serves the same files over the tunnel (port 80
  at 10.77.0.1) and over loopback (port 8080), and `ftp://10.77.0.1:21/` serves FTP inside the tunnel.
- Which inner ports serve which listen URLs is exactly the listen URLs' ports: port 0 takes the next free port from 49152 up
  (the stack reports it as the listener's `BoundPort`, like a socket's). A SYN to an inner port nobody serves is answered RST, a
  UDP datagram ICMP port-unreachable.
- **Stream protocols** (`http`, `ftp`, `smtp`, `imap`, `pop3`, `ldap`, `mqtt`, `telnet`, `dict`, `gopher`, `rtsp`, `ssh`/`sftp`/`scp`,
  `smb`, the extended TCP servers and the DNS server's TCP port) get `IConnectionListener`s. **Datagram protocols** (`dns`, `tftp`,
  `coap`, `http3`'s UDP) need UDP inside the tunnel: the datagram listeners of BL-2790 (Amendment 1).
- **TLS** (`https`, `ftps`, `imaps`) needs a tunnel connection that can `UpgradeToTlsAsync`. Protocol servers never construct an
  `SslStream` (root `CLAUDE.md`), and `Surl.Networking` alone does, so BL-2792 added an `ITlsStreamUpgrader` to
  `Surl.Protocol.Abstractions`, implemented in `Surl.Networking` over `ServerTlsHandshake` and handed to the tunnel endpoint by
  `Surl.Composition`. Landed in BL-2792: `ITlsStreamUpgrader.UpgradeAsync(transport, listenUrl, token)` and `TlsStreamUpgrader` over the listener's
  `ServerTlsSettings`; `WireGuardTunnel` takes the upgrader, and `Surl.Composition` passes it when it composes the tunnel (BL-2713), so no TLS refusal
  is needed. A tunnel listener given no upgrader never serves plaintext for a TLS scheme: its connection's `UpgradeToTlsAsync` throws `NotSupportedException`.
- **Event and fault wiring is the composition's own.** Because the composed server receives an ordinary `IConnection`, its logins,
  routes, faults, recording and events work unchanged, and the exchange log shows the client's inner address.
- **Cross-protocol.** Inner servers and loopback servers are composed in one instance, so they share the same stores (a file `PUT`
  over a socket is a `GET` target inside the tunnel).

### 6. Stand-in contract (ADR-0210 decision 6)

1. **Store.** None of its own. The peer's configuration (keys, allowed peers) is fixed for the instance's life, as a served
   directory is. Sessions are in memory, never in a snapshot or the control endpoint's store list, and `reset` drops every session
   (a client's next datagram is silently ignored until it handshakes again, which is a client's rekey).
2. **Events.** Two kinds of event, no wiring of its own:
   - a handshake judged is a `LoginJudgedEvent` (`Scheme` `wireguard`, `Account` the client's public key in base64, which is
     public, `Mechanism` `noise-ikpsk2`, `IsAccepted`, `IsRefusedByFault`), published for each initiation that reaches the
     decrypted-static-key step, so an unknown key or a replayed timestamp is a refused login, and a datagram that fails earlier
     (wrong length, bad `mac1`) is dropped with no event, since the whitepaper treats it as noise;
   - one **new event kind**, `TunnelSessionEvent(long? ExchangeId, string Scheme, string PeerPublicKey, string State, long PacketsReceived, long PacketsSent, long BytesReceived, long BytesSent)`,
     published on `established` (key confirmation), `rekeyed` and `ended` (expiry on the clock, the instance stopping, or `reset`),
     with the counters of the session at that moment. This is the tunnel layer's event, so an `Integration` test with the Curl
     port's client (ADR-0210 decision 2, kind C) asserts on it - handshake completed, packets carried (`PacketsReceived` greater than
     0 on `ended`) - and never on the tunnelled `http`, which an original server's own tests prove over TCP. Following ADR-0189's
     `CookieReceivedEvent` and ADR-0171, a filed task adds the record to `Surl.Protocol.Abstractions` and makes it reach `Surl.Api`,
     `Surl.Mcp` and the control endpoint. The event holds no key, nonce or packet bytes.

     Each inner exchange is the composed server's own: an inner HTTP request is an ordinary exchange whose client endpoint is the
     client's inner address.
3. **Seed, reset, snapshot.** The peer's keys are seeded by `--wireguard-private-key` or `--wireguard-seed` (decision 8). Reset and
   snapshot never change a key. A test seeds the peers it allows by `--wireguard-peer`, and the stores of the protocols inside
   the tunnel are seeded as they are today.
4. **Faults.** Per listener, as ADR-0124 has it, with `scheme=wireguard`:
   - `refuse-login` refuses a handshake: the initiation is judged `IsRefusedByFault` and unanswered, with an optional `mode=cookie`
     that instead answers every initiation with a cookie reply (the under-load path, decision 2), so a test reaches it without a
     flood;
   - `drop` drops each transport data datagram it matches in either direction (the TCP stack's retransmission then recovers it,
     which is how a test proves a client handles loss), with `times=` and `every=` as other faults have;
   - `delay` delays each transport data datagram by the given time on the injected clock;
   - `error` and `out-of-space` do not apply. No new fault kind.
   The fault plan is read where the datagram is received and where it is sent, so a rule never needs the stack's knowledge.
5. **Time and randomness.** Every timer of decision 2, the TIME-WAIT, the retransmission timer and the cookie secret's rotation read the
   injected `TimeProvider`. The ephemeral key, the sender index, the cookie secret and the cookie's nonce come from an
   `IWireGuardRandom` (decision 8), not `IIdentifierRandom`; the stack's initial sequence numbers come from `IIdentifierRandom`
   so `--random-seed` repeats them.

### 7. The three hosts and `--aihelp`

- `surl`: the options of decision 3 with their `OptionArgumentType` and categories `wireguard`, `security` and `testing` (the seed),
  the `wireguard` scheme's `HelpCategories` row, a new topic `wireguard` (about text with ADR-0083 decision 8's sentence that the Curl
  port's client is the client for this scheme, and an example that starts the peer with an inner `http` listener and shows the key line, with no curl line, since upstream curl has no WireGuard option; the Curl port's `--wireguard` is named in prose only), and the topic list in
  `AiHelpTextTests` grows by one. Without `wireguard://` nothing changes. `SURL_EXTENSIONS=0` turns the scheme and every
  `--wireguard-*` option off (kind C, ADR-0210 decision 4).
- `Surl.Api`: `SurlServerOptions` members `WireGuardPrivateKey` (the key's base64 as a string, so an in-memory test needs no file,
  passed through `ApiTestSeams.StartFiles` as other key files are), `WireGuardPeers` (public key, optional client address,
  optional preshared key), `WireGuardAddress`, `WireGuardMtu`, `WireGuardAcceptAnyPeer` and `WireGuardSeed`. Added, never
  repurposed; a misused value is an `ArgumentException`. A test that needs an extended server sets `AreExtensionsTurnedOn = true`.
  The running instance exposes its public key (a `Surl.Api` member reading the status line's key) for the test's initiator.
  The library's own initiator (BL-2705) is public in `Surl.Cryptography.Noise` so a .NET test needs no second implementation.
- `surl-mcp`: `start_server` takes the same through `arguments`; the start log carries the `wireguard public key:` line, a key
  path is a local path `StartServerSafetyCheck` already classifies, and `get_exchanges` shows the `TunnelSessionEvent` and the
  `LoginJudgedEvent`. No new tool.
- A non-.NET suite uses the control endpoint's event stream for the same two events.
- `PeerDisclosureCoverageTests` (ADR-0207) gets the server's row: a peer learns no private key, preshared key or cookie secret,
  no exception text, and a refused handshake is silent.

### 8. Determinism and keys

- Without options, the peer's private key, ephemeral keys, sender indexes and cookie secrets come from
  `RandomNumberGenerator`: ADR-0124 decision 6 keeps keys and nonces off `IIdentifierRandom`.
- `--wireguard-seed <n>` (`WireGuardSeed`, 0 to 2^63-1) makes every one of them repeatable, through an `IWireGuardRandom` of
  the server library (cryptographic by default; seeded as HMAC-BLAKE2s-256 in counter mode over the seed and a label, `static`,
  `ephemeral`, `index`, `cookie`, one stream per label, as ADR-0215 decision 8 and ADR-0211 decision 8). The same seed gives
  the same generated key and public key line, and a test pins it. It is not `--random-seed`: widening that would make every
  non-secret source predictable too. A seeded key is guessable, so the option warns and a test of a real client uses
  `--wireguard-private-key` instead; the seed exists for a recording or a repeatable handshake in a self-contained test.
- A real client contributes its own ephemeral key and timestamp, so a seeded peer's responses repeat only for a client whose
  handshake repeats (as ADR-0215 says of OHTTP). A unit test with the library's initiator and a seeded source is repeatable end
  to end, which is where the repeatability is proved.

### 9. What this means for the chain

Each change is logged in the task; tasks filed by this ADR are marked:

- **BL-2704** is unchanged; it is also the HMAC-BLAKE2s the seeded random uses.
- **BL-2705** adds the RFC 8439 AEAD inside `Surl.Cryptography.Noise`, references `ChaCha20` and `Poly1305` and `Curve25519`, and
  exposes the initiator publicly.
- **BL-2706** also adds `IWireGuardRandom` with its two implementations, the `LoginJudgedEvent` of decision 6, the refusal rules
  of decision 2, and the `TunnelSessionEvent`'s `established`; it depends on the event task.
- **BL-2707** adds HChaCha20 to `Surl.Cryptography.ChaCha20` (touches it), the under-load rule of decision 2, the cookie rotation,
  and the `rekeyed` and `ended` events and the three-session rule.
- **BL-2708** is IPv4, ICMP echo and unreachable, UDP packets and the sink; datagram listeners on UDP shipped in BL-2790 (Amendment 1).
- **BL-2709** and **BL-2710** are unchanged except for the limits of decision 4 (15 retransmissions, TIME-WAIT 2 minutes).
- **BL-2711** adds `TunnelListenerFactory` and the by-address rule of decision 5, the inner-address cryptokey check, and the `drop`
  and `delay` faults of decision 6.
- **BL-2712** takes the option table of decision 3 (adds `--wireguard-mtu`, `--wireguard-accept-any-peer` and `--wireguard-seed`).
- **BL-2713** registers `wireguard` and its `--aihelp` topic and applies the by-address rule in `Surl.Composition`.
- **BL-2714** names the `SurlServerOptions` members of decision 7.
- **Filed (six):** the `TunnelSessionEvent` and its ADR-0171 reach; UDP inside the tunnel (datagram listeners and ICMP
  port-unreachable); IPv6 inside the tunnel; a tunnel connection that upgrades to TLS (`ITlsStreamUpgrader`); the Curl port as an
  `Integration` client, `CurlPortClientTunnelsSurlWireGuardTests`; and the whole-fetch test through a lossy sink with the `drop`
  fault.

## Consequences

Good:
- A test fetches through a WireGuard tunnel to surl's own servers with no TUN device, no administrator rights and no network,
  alone or beside every other protocol in one instance, on port 0.
- No protocol server changes: the peer is a listener source, so logins, routes, faults and events work unchanged.
- Hand-built BLAKE2s, Noise and TCP are each in their own library at 100% coverage; the TCP is reusable by the MASQUE proxy.
- Handshake and session facts (a client's key, a refused handshake, packets carried) are on the one event stream.

Costs and caveats:
- IPv4 first. IPv6 inside the tunnel (BL-2791), UDP datagram listeners (BL-2790) and TLS (BL-2792, so `https`) have since shipped; see Amendment 1.
- The TCP is deliberately small: no congestion control, SACK or window scaling. Throughput over a fast link is limited to a
  65,535-byte window per round trip, ample for a test.
- A server that opens further listeners itself (`ftp` passive mode) gets them from the same listener factory, so inside the tunnel
  they are tunnel ports; BL-2711 tests the seam with an echo server and an FTP passive transfer is left to the first FTP user.
- Only responder behaviour is built into the peer; `surl` never starts a handshake or forwards to another peer.
- The cookie `under load` rule is stand-in sized (16 initiations a second), not the kernel's.
- Sessions are lost when the instance stops; a client rehandshakes.

## Alternatives considered

- **A TUN device (kernel or `wintun`).** A real interface needs a driver and administrator rights, cannot run on port 0 beside other
  instances, and breaks root `CLAUDE.md`'s embeddable and deterministic rules. Rejected.
- **A socket-per-connection relay**, accepting the inner TCP segments by opening a loopback `TcpClient` per tunnel connection and
  copying bytes. It still needs a TCP state machine to terminate the tunnel's TCP, so it saves nothing and adds a real socket and
  its timing (not deterministic). Rejected.
- **A full TCP/IP stack** with congestion control, SACK, window scaling, options and IPv6 from the start. Rejected: a stand-in
  needs a correct, recoverable, readable endpoint, not performance, and each omission is documented and testable.
- **The peer inside each protocol server** (a WireGuard option on `http`). Rejected: a tunnel is not a feature of one server, and
  the by-address rule serves every protocol at once.
- **Initiating handshakes (a full peer).** Rejected: `surl` answers, as every server does; a test's client initiates.
- **Seeding the key from `--random-seed`.** Rejected for ADR-0124 decision 6's reason; the seed is its own opt-in with a warning.

## Amendment 1 (2026-12-17): IPv6, UDP datagram listeners and TLS shipped

Decided by Claude under Stewart's delegation. The three pieces this ADR first named as filed tasks are built, so the lines above that
spoke of them in the future tense now point here:

- **IPv6 inside the tunnel** shipped as BL-2791: the endpoint speaks the family of its own address, and a client's address may be IPv4 or IPv6.
- **UDP datagram listeners** shipped as BL-2790: `TunnelEndpoint.ListenUdp` hands out one flow per inner address and port, so `dns`, `tftp`, `coap` and the UDP of `http3` can be served inside the tunnel.
- **TLS inside the tunnel** shipped as BL-2792: a tunnel connection upgrades through an `ITlsStreamUpgrader`, so `https`, `ftps` and `imaps` listen URLs on the tunnel address work.

The routing order for a packet the endpoint writes is, as `WireGuardTunnel.RouteOf` has it: (1) the listed client whose address is the
destination, else (2) the client learned from the source address of an accepted unlisted peer's packets, else (3) the first listed
client with no address; a packet nobody may receive is dropped.
