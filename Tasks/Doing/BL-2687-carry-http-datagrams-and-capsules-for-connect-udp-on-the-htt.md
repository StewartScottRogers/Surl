---
id: BL-2687
title: Carry HTTP Datagrams and capsules for connect-udp on the HTTP/3 server (RFC 9297)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2684]
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2687 — Carry HTTP Datagrams and capsules for connect-udp on the HTTP/3 server (RFC 9297)

## Goal

`Surl.Http3`'s extended CONNECT support lets a handler accept `:protocol` `connect-udp` on a request stream. The handler then sends and receives HTTP Datagrams (QUIC DATAGRAM frames carrying the quarter stream ID) and `DATAGRAM` capsules, as RFC 9297 says.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design.

`Http3ExtendedConnectSession` and `IHttp3ExtendedConnectHandler` already serve WebTransport, which uses datagrams. Read what they carry first. If datagrams and capsules are already general enough, this task adds only the `connect-udp` registration, `SETTINGS_H3_DATAGRAM` and tests, and says so in Notes.

Oracle: specification (ADR-0210):
- RFC 9297 sections 2 (HTTP Datagrams, the quarter stream ID), 3 (the Capsule Protocol and `DATAGRAM` capsule type 0x00) and 3.2;
- RFC 9298 section 3 (the `Capsule-Protocol: ?1` field);
- RFC 9221 (QUIC DATAGRAM).

## Acceptance criteria

- [ ] A handler registered for `connect-udp` (and one for `connect-ip`) receives a QUIC DATAGRAM whose quarter stream ID matches its stream, and a datagram for another stream is not delivered to it (tests).
- [ ] The handler's sent datagrams carry the right quarter stream ID, and `DATAGRAM` capsules on the stream are read and written (tests).
- [ ] `Http3ExtendedConnectSession.SendHttpDatagramAsync` sends a QUIC DATAGRAM when the client sent `SETTINGS_H3_DATAGRAM` = 1 and the payload fits its `max_datagram_frame_size`, and otherwise a `DATAGRAM` capsule; one that fits neither is dropped (tests). `SETTINGS_H3_DATAGRAM` is already sent with any handler registered, and a test says so.
- [ ] WebTransport's tests still pass unchanged.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Http3.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: what exists is general enough (capsules, datagrams, held early datagrams, `SETTINGS_H3_DATAGRAM`); the task shrinks to the two registrations, `SendHttpDatagramAsync` with the capsule fallback (decision 2), and the unchanged WebTransport tests. Say in Notes what was already enough.
- 2026-12-11: Backlog -> Doing.
