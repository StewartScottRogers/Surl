---
id: BL-2779
title: Accept extended CONNECT in Surl.Http2 (RFC 8441 SETTINGS_ENABLE_CONNECT_PROTOCOL)
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2778]
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2779 — Accept extended CONNECT in Surl.Http2 (RFC 8441 SETTINGS_ENABLE_CONNECT_PROTOCOL)

## Goal

`Surl.Http2` can do the following:
- advertise `SETTINGS_ENABLE_CONNECT_PROTOCOL` = 1 when its host asks;
- accept a `CONNECT` with `:protocol`, `:scheme`, `:path` and `:authority`;
- hand the stream to an injected extended-CONNECT handler as a bidirectional byte stream over DATA frames, with flow control;
- answer `200`, or the handler's refusal.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) is the design. `Surl.Http3`'s `IHttp3ExtendedConnectHandler` is the shape to mirror. `Http2ConnectionServer` is where SETTINGS and request heads are read. Without the setting, a `CONNECT` with `:protocol` stays a stream error as today.

Oracle: specification (ADR-0210): RFC 8441 sections 3 (the setting), 4 (the extended CONNECT method: `:protocol` only when the setting was sent, else `PROTOCOL_ERROR`) and 5 (the WebSocket mapping). Frames in tests are written by hand with `Surl.Hpack`.

## Acceptance criteria

- [x] With the handler configured, the server's SETTINGS carries 0x8 = 1 (a test on the bytes).
- [x] An extended CONNECT reaches the handler with its pseudo-headers. The handler's `200` is written, and DATA frames carry bytes both ways under flow control (tests).
- [x] `:protocol` without the setting, and an extended CONNECT missing `:path` or `:scheme`, each get the RFC's stream error (tests).
- [x] END_STREAM from either side closes the handler's stream, and RST_STREAM aborts it (tests).
- [x] Without a handler, behaviour is unchanged (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.
- [x] A registered handler gets only the `:protocol` values it names; any other is answered `501` with `content-length: 0` (a test).
## Notes

ADR-0227 decision 1: the handler seam is `IHttp2ExtendedConnectHandler` (a `Protocol` string and `ServeSessionAsync`), like `IHttp3ExtendedConnectHandler`. The setting (0x8 = 1) is sent only when a handler is registered, once, never lowered. `:protocol` without the setting, and a missing `:path`, `:scheme` or `:authority`, are stream errors `PROTOCOL_ERROR`; a `:protocol` value no handler names is `501` when a handler exists (decision 2 check 1); a `connection` or `upgrade` field is the same malformed stream error. Reaching the handler from a listener is BL-2780.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by ADR-0227 (BL-2778).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Surl.Http2 seam built (IHttp2ExtendedConnectHandler, Http2ExtendedConnectSession); RFC 8441 raw re-read agrees with ADR-0227. Coverage measured: Surl.Http2.UnitLibrary 100% line, 100% branch, worst CRAP 7.
- 2026-12-12: Doing -> Done. Surl.Http2 accepts extended CONNECT: IHttp2ExtendedConnectHandler, setting 0x8, 501, stream errors; Http2 library 100% line and branch
