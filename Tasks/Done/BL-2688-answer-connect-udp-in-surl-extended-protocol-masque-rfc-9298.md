---
id: BL-2688
title: Answer CONNECT-UDP in Surl.Extended.Protocol.Masque (RFC 9298)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2685, BL-2687, BL-2795]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Surl.slnx]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2688 — Answer CONNECT-UDP in Surl.Extended.Protocol.Masque (RFC 9298)

## Goal

`Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary` does three things:
- answers an extended CONNECT with `:protocol` `connect-udp` and a path that fits its URI template with `200`;
- opens an outbound UDP flow to the target through the datagram seam;
- relays context-ID-0 HTTP Datagram payloads both ways.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. BL-2685 added the seam and BL-2687 gave HTTP/3 the datagrams.

An extended server references only `Surl.Protocol.Abstractions` and the horizontal libraries (ADR-0083), here `Surl.Http3`, `Surl.Quic` and `Surl.Qpack`.

Oracle: specification (ADR-0210):
- RFC 9298 sections 2 (the URI template `/.well-known/masque/udp/{target_host}/{target_port}/` or ADR-0216's), 3 (request and response rules, and the errors for a bad template or target) and 4 (context ID 0, with unknown context IDs dropped);
- RFC 9209 `Proxy-Status` on errors, if ADR-0216 adopts it.

Test bytes are written from those sections.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist, are listed in `Surl.slnx` under `/Protocols/Proxy/` in ordinal order, and have a `CLAUDE.md`.
- [x] A valid CONNECT-UDP gets `200` with `Capsule-Protocol: ?1`, and a datagram payload reaches the in-memory UDP target and its reply comes back (tests).
- [x] The judgement order of ADR-0216 decision 3 holds (tests): `400` for a `:scheme` other than `https`, then `407` for a login needed and missing, then `404` for a path outside both templates, `400` for a malformed variable and `405` with `allow: CONNECT` for another method, then `403`, `502` or `504` from the seam's failure. Each `4xx` and `5xx` of the last two steps carries `proxy-status: surl; error=<type>` and no body.
- [x] A datagram with a context ID other than 0 is dropped (a test).
- [x] The stream closing closes the UDP flow, and a flow idle for 120 s on the manual clock is closed (tests).
- [x] A reply goes as a QUIC DATAGRAM, or as a `DATAGRAM` capsule when the client takes no datagrams or it does not fit (tests).
- [x] A `LoginJudgedEvent` (scheme `masque`) and a `MasqueTunnelEvent` `opened`, `refused` and `closed` with counters are published (tests; the record is BL-2795).
- [x] `ProtocolIsolationTests` allows the server's references to `Surl.Http3`, `Surl.Quic` and `Surl.TunnelIp` and nothing else.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

- Library Surl.Extended.Protocol.Masque.UnitLibrary (CONNECT-UDP only; CONNECT-IP is BL-2689, the fault plan BL-2796, registration and the protocol server wrapper with its certificate source BL-2690). Measured with Measure-CodeQuality.ps1 on 2026-12-11: 100% line, 100% branch, worst CRAP 7, 60 members, 115 tests.
- The library references Abstractions, Http3 and Quic only; Surl.TunnelIp joins with BL-2689. ProtocolIsolationTests pins that it may reference those three and TunnelIp and nothing else. Surl.Http3.UnitLibrary gained one InternalsVisibleTo for the new test project, as WebTransport has.
- The MasqueTunnelEvent counters count the context-0 payloads relayed (not dropped ones). A failed relay on the flow ends the tunnel (noted in the log, never sent to the peer) and the stream ends with FIN.
- A :scheme/:authority missing altogether never reaches the handler (Surl.Http3 rejects such a request first); the judge's rule for them is unit-tested with a hand-built head.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: judgement order, `Proxy-Status`, `404` for a path outside the templates (not `400`), the datagram-or-capsule reply, idle timeout, events and the isolation allowance; depends on BL-2795 as well.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. CONNECT-UDP (RFC 9298) answered by Surl.Extended.Protocol.Masque: 200 with capsule-protocol, outbound UDP relay both ways, ADR-0216 judgement order, idle close, tunnel events; 100% line and branch
