---
id: BL-2688
title: Answer CONNECT-UDP in Surl.Extended.Protocol.Masque (RFC 9298)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2685, BL-2687]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Surl.slnx]
requirement: none
created: 2026-12-11
completed:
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

- [ ] The project and its `.UnitTests` twin exist, are listed in `Surl.slnx` under `/Protocols/Proxy/` in ordinal order, and have a `CLAUDE.md`.
- [ ] A valid CONNECT-UDP gets `200` with `Capsule-Protocol: ?1`, and a datagram payload reaches the in-memory UDP target and its reply comes back (tests).
- [ ] A path outside the template is `400`, a target not allowed is `403`, and a login needed and missing is `407`, each as ADR-0216 decides (tests).
- [ ] A datagram with a context ID other than 0 is dropped (a test).
- [ ] The stream closing closes the UDP flow (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
