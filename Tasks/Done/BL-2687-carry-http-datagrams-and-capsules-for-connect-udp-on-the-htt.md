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
completed: 2026-12-11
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

- [x] A handler registered for `connect-udp` (and one for `connect-ip`) receives a QUIC DATAGRAM whose quarter stream ID matches its stream, and a datagram for another stream is not delivered to it (tests).
- [x] The handler's sent datagrams carry the right quarter stream ID, and `DATAGRAM` capsules on the stream are read and written (tests).
- [x] `Http3ExtendedConnectSession.SendHttpDatagramAsync` sends a QUIC DATAGRAM when the client sent `SETTINGS_H3_DATAGRAM` = 1 and the payload fits its `max_datagram_frame_size`, and otherwise a `DATAGRAM` capsule; one that fits neither is dropped (tests). `SETTINGS_H3_DATAGRAM` is already sent with any handler registered, and a test says so.
- [x] WebTransport's tests still pass unchanged.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Http3.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Already enough in `Surl.Http3` (ADR-0216 decision 2): capsule reading and writing, HTTP datagrams by quarter stream ID (128 wait, oldest dropped), datagrams held before their `CONNECT`, `SETTINGS_H3_DATAGRAM` sent with any handler registered. Added only `Http3ExtendedConnectSession.SendHttpDatagramAsync` (QUIC DATAGRAM when the client sent `H3_DATAGRAM` = 1 and the frame fits `max_datagram_frame_size`, else a `DATAGRAM` capsule, else dropped and `false`), `Http3ExtendedConnect.HasClientEnabledDatagrams`, and tests with `connect-udp` and `connect-ip` handlers. No `connect-udp` registration lives in `Surl.Http3` itself: a handler's `Protocol` is its registration.

RFC sections checked against the texts: RFC 9297 3.5 (DATAGRAM capsule) correct, 2.1, 2.1.1, 3.2, 3.4 correct; RFC 9484 4.7 (capsules; 4.7.1 to 4.7.3) correct, section 3 is client configuration (the URI template), 5 context IDs, 6 payload format correct; RFC 9298 corrections made in ADR-0216: the payload format and context ID 0 are section 5 (context IDs are section 4), request and response are 3.4 and 3.5. The task's "RFC 9298 section 3 (`Capsule-Protocol: ?1`)" is 3.4 and 3.5. Surl.Http3.UnitLibrary measured: 0 failing members (100% line and branch, complexity, CRAP).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: what exists is general enough (capsules, datagrams, held early datagrams, `SETTINGS_H3_DATAGRAM`); the task shrinks to the two registrations, `SendHttpDatagramAsync` with the capsule fallback (decision 2), and the unchanged WebTransport tests. Say in Notes what was already enough.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Surl.Http3 sends HTTP datagrams as a QUIC DATAGRAM or a DATAGRAM capsule (SendHttpDatagramAsync); connect-udp and connect-ip handlers proven by tests; ADR-0216 RFC sections corrected
