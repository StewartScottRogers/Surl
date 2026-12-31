---
id: BL-2994
title: Find why HTTP/3 through masque sometimes fails when curl checks the certificate
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Http3.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2994 — Find why HTTP/3 through masque sometimes fails when curl checks the certificate

## Goal

It is known whether Surl puts tunnelled datagrams or handshake messages out of order, and if it does, it no longer does.

## Context

Number 2 in Surly's Curl report (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Curl-bug-report.md): the Curl port through `masque://` to an `https` HTTP/3 server fails in 4 of 8 runs with `--cacert` (`The client sent the TLS alert UnexpectedMessage`, or a timeout) and in 0 of 8 with `-k`. Curl has the report too. The Curl port is never evidence that Surl is right or wrong (ADR-0003, ADR-0083): use it only to find where to look, and judge Surl by the RFCs (9000, 9001, 9298) and unit tests with bytes written from them. Datagrams may arrive in any order, so a client must cope with that; what Surl must not do is lose, repeat or corrupt them, or send TLS messages out of order within a CRYPTO stream.

## Acceptance criteria

- [x] Notes record what Surl sent, in order, in a failing run and in a good run.
- [x] A fault in Surl has a test that failed before its fix; if there is none, Notes say what was checked and what in the client explains the alert.
- [x] Curl is told the finding, through the coordinator (message 20261224T163216Z).
- [x] No code changed (no fault found in Surl), so there is no changed code to measure for coverage.

## Notes

Finding (2026-12-24): no fault found in Surl; no code changed. The evidence points at the client. **Observed** and **inferred**
are kept apart below. The port is used here only to find where to look; nothing below is a verdict from its output (ADR-0083).

### Observed

Windows 11, Surl built from `factory/phase-1` at af146b361, client the port build pinned in `CurlPortBuilds.json` (b2557fd9),
certificate and commands as in Surly's report, plus `-m 15` and tracing.

| Client options | Failed |
| --- | --- |
| `--cacert` | 0 of 2, 9 of 30, 3 of 16, 2 of 8, 2 of 8 |
| `-k` | 0 of 20 |
| `--cacert --proxy-insecure` (target checked, proxy not) | 5 of 20 |
| `-k --proxy-cacert` (proxy checked, target not) | 0 of 20 |

- The client reaches the proxy by the HTTP/1.1 `Upgrade` over TCP and TLS, not HTTP/3. So every tunnelled datagram is a
  `DATAGRAM` capsule on one TLS stream, and QUIC `DATAGRAM` ordering plays no part on the proxy leg.
- The client's messages in failing runs: `The client sent the TLS alert UnexpectedMessage` (most), and once or twice
  `Unable to read data from the transport connection: The I/O operation has been aborted ...`. In some, `hello` had arrived first.
- The proxy's side of a failing run: its read of the tunnel fails, in most with `SslStream`'s `0x80090326` (message unexpected
  or badly formatted), in the others with the connection reset or aborted by the peer.
- What Surl's proxy sent (`--trace`, one line a capsule, in order; bytes of TLS plaintext, then the first QUIC packet in it),
  after the `101` reply:

  | Run | Capsules |
  | --- | --- |
  | good | 1204 Initial, 297 Handshake, 47, 46, 52, 45, 45, 127, 54, 49 (all 1-RTT from 47 on) |
  | failing | 1204 Initial, 297 Handshake, 47, 46, 52, 45, 45, and then the client is gone |
  | failing (another trace) | the same ten as the good run, then the relay fails |

  The order and sizes are the same in good and failing runs.

### What was checked in Surl

- `MasqueUdpTunnel` has one loop reading the origin flow and it awaits each send, so datagrams leave in the order they arrived.
- `Http1MasqueTunnelStream.WriteCapsuleAsync` writes a capsule whole, one writer at a time (a semaphore).
- `QuicOrderedBytes`, `QuicCryptoReassembly` and the server's retransmission keep each `CRYPTO` byte at its own offset, so a
  repeat or a late frame carries the same bytes at the same offset.
- No TLS handshake message of the inner connection travels outside `CRYPTO` frames.

### Inferred, from reading the port's source (not instrumented)

At commit b2557fd9 and still at the port's `master` on 2026-12-24:

1. `Curl.Quic`'s `QuicConnection.ReceiveOrTimeOutAsync` cancels the datagram channel's pending receive whenever a QUIC timer
   is due or a stream change wakes its loop, and carries on using the channel.
2. For `--masque` that receive is a read of the port's own TLS stream to the proxy. `Tls13RecordLayer.ReceiveAsync` reads the
   5-byte record header, then the body, into local buffers. Cancelled between or inside those reads, the bytes already taken
   off the socket are dropped.
3. The next read takes the middle of a record for a header, so the port raises `unexpected_message` itself and sends that
   alert to the proxy. This explains the client's message, the proxy's failed read, and the aborted-read variant.
4. `--cacert` for the target makes the inner certificate check take time inside the handshake, after which timers are already
   due while proxy bytes wait, which makes the cancel likelier. `-k` would make it rare, not impossible.

Surl cannot avoid this: it already sends each capsule in one write.

### Text to send to Curl (coordinator)

> Surly's bug report 2026-12-24T0844 number 2 (HTTP/3 through `--masque` with `--cacert` fails about one run in three): we find
> no fault in Surl, and reading your source we think it is in the port. This is inferred from the code, not instrumented.
> `QuicConnection.ReceiveOrTimeOutAsync` cancels a pending `channel.ReceiveAsync` on a timer or wake and reuses the channel.
> Under `--masque` over HTTP/1.1 that cancels `Tls13RecordLayer.ReceiveAsync`, which holds a partly read record header or body
> in locals, so those bytes are lost, the stream is misframed and your client raises `unexpected_message`. A cancelled TLS
> read needs to keep what it has read (or the channel needs one read kept pending across wakes). Seen at b2557fd9: `--cacert`
> 16 failures in 64 runs, `-k` 0 in 20, `--cacert --proxy-insecure` 5 in 20, `-k --proxy-cacert` 0 in 20. The code is the same
> on your `master` today.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Reproduced with the pinned port; no fault found in Surl, cause inferred in the port's TLS read under cancellation. Text for Curl is in Notes.
- 2026-12-24: Doing -> Blocked. Waiting for the coordinator to send Curl the text in Notes, then tick that box and move to Done; everything else is finished
- 2026-12-24: Blocked -> Doing.
- 2026-12-24: Doing -> Done. no fault found in Surl, and Curl has been told where its client loses bytes
