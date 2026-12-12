---
id: BL-2677
title: Build Binary HTTP request and response codecs in Surl.ObliviousHttp (RFC 9292)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2675]
touches: [Protocols/Http/Surl.ObliviousHttp.UnitLibrary, Protocols/Http/Surl.ObliviousHttp.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2677 — Build Binary HTTP request and response codecs in Surl.ObliviousHttp (RFC 9292)

## Goal

`Protocols/Http/Surl.ObliviousHttp.UnitLibrary` reads a known-length and an indeterminate-length Binary HTTP request into method, scheme, authority, path, fields and content. It writes a known-length Binary HTTP response with optional informational responses and trailers.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) places the library. BL-2678 adds OHTTP to it.

Oracle: specification (ADR-0210): RFC 9292 sections 3 (format, framing indicators 0 to 3, QUIC variable-length integers) and 5 (the examples). Test bytes are those examples, copied from the RFC.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Protocols/Http/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row as ADR-0215's amendment gives it (no project reference yet; BL-2678 adds `Surl.Cryptography.Hpke.UnitLibrary`).
- [x] RFC 9292 section 5's request examples, known-length and indeterminate-length, decode to the expected fields (tests).
- [x] A response written by the library equals section 5's known-length response example byte for byte, informational `102` included (a test).
- [x] A truncated message, a bad framing indicator and padding that is not zero are each a named malformed result, never an exception (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decision 1: the library has no HttpRequest or HttpAnswer and no socket; BL-2678 adds its one reference, Surl.Cryptography.Hpke. Its isolation row is empty until then.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Binary HTTP (RFC 9292) request reader and request/response writer in Surl.ObliviousHttp, figures 8, 9, 11, 13 replayed; 100% line and branch
