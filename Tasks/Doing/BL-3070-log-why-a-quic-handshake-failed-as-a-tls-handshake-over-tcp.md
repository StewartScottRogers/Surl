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
completed:
---
# BL-3070 — Log why a QUIC handshake failed, as a TLS handshake over TCP already is

## Goal

When a client cannot connect over QUIC, surl's log says why, on every scheme served over QUIC.

## Context

Found by BL-3069. Over TCP the serving engine notes `TLS handshake failed: <reason>`. Over QUIC the handshake is `Surl.Quic`'s, and when it fails (no client certificate where one is required, no common ALPN, a broken transport parameter) the application protocol never starts, so nothing notes the reason: the log shows the exchange opened, the bytes and the exchange ended. BL-3069 made the reason available as `ViolationClose`; HTTP/3, WebTransport, MASQUE and DNS over QUIC all run on `QuicDatagramFlowServer`.

## Acceptance criteria

- [ ] A failed handshake is noted once, in the wording the TCP side uses, with the reason, on HTTP/3, WebTransport, MASQUE and DNS over QUIC. The note is written in one place, not once per server.
- [ ] A client that refuses surl's certificate, one that offers no common ALPN, one without a required certificate and one that goes silent before the handshake ends can be told apart.
- [ ] DNS over QUIC also notes a rule broken after the handshake, as HTTP/3 does since BL-3069.
- [ ] A test with pinned upstream curl over HTTP/3 shows the note for a certificate curl refuses. What curl sent was measured first.
- [ ] No byte on the wire changes, a peer's words are escaped, and coverage of each library changed is 100% line and branch.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
