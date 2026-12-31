---
id: BL-3070
title: Log why a QUIC handshake failed, as a TLS handshake over TCP already is
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: NFR-002
created: 2026-12-28
completed: 2026-12-28
---
# BL-3070 — Log why a QUIC handshake failed, as a TLS handshake over TCP already is

## Goal

When a client cannot connect over QUIC, surl's log says why, on every scheme served over QUIC.

## Context

Found by BL-3069. Over TCP the serving engine notes `TLS handshake failed: <reason>`. Over QUIC the handshake is `Surl.Quic`'s, and when it fails (no client certificate where one is required, no common ALPN, a broken transport parameter) the application protocol never starts, so nothing notes the reason: the log shows the exchange opened, the bytes and the exchange ended. BL-3069 made the reason available as `ViolationClose`; HTTP/3, WebTransport, MASQUE and DNS over QUIC all run on `QuicDatagramFlowServer`.

## Acceptance criteria

- [x] A failed handshake is noted once, in the wording the TCP side uses, with the reason, on HTTP/3, WebTransport, MASQUE and DNS over QUIC. The note is written in one place, not once per server.
- [x] A client that refuses surl's certificate, one that offers no common ALPN, one without a required certificate and one that goes silent before the handshake ends can be told apart.
- [x] DNS over QUIC also notes a rule broken after the handshake, as HTTP/3 does since BL-3069.
- [x] A test with pinned upstream curl over HTTP/3 shows the note for a certificate curl refuses. What curl sent was measured first.
- [x] No byte on the wire changes, a peer's words are escaped, and coverage of each library changed is 100% line and branch.

## Notes

- `QuicDatagramFlowServer.ServeAsync` throws `TlsHandshakeException` for a connection that ended with its
  handshake unfinished, so the serving engine's own `TLS handshake failed: <reason>` note is written,
  at `info` level, for every server on QUIC. The reasons:
  - `surl closed the QUIC connection on the TLS alert NoApplicationProtocol (120), transport error 0x178: <rule>`
    (also `CertificateRequired (116)`), or `... with transport error 0x8 (<name>): <rule>`.
  - `the client closed the QUIC connection with transport error 0x1 (InternalError)`, or `... on the TLS alert
    UnknownCa (48), transport error 0x130`, or `... with NO_ERROR`, with `, giving the reason "..."` when given.
  - `no handshake within the head timeout of 30 s`
  - `no handshake within the QUIC idle timeout; the connection was discarded without a close`
- Measured with a verbose surl run and the pinned 8.21.0 OpenSSL build on Windows: curl refusing the
  self-signed certificate exits 60 and closes with INTERNAL_ERROR, naming no TLS alert and giving no
  reason, so the log cannot say it was the certificate.
- The note is written when the exchange ends: after the closing or draining state, about three probe
  timeouts, and at once at shutdown.
## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. a failed QUIC handshake is noted as TLS handshake failed with its reason on every server over QUIC
