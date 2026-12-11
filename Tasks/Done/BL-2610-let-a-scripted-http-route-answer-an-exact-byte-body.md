---
id: BL-2610
title: Let a scripted HTTP route answer an exact byte body
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2609]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/ScriptedHttpResponses.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/ScriptedHttpRoute.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/ScriptedHttpResponsesTests.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.ScriptedResponses.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2610 — Let a scripted HTTP route answer an exact byte body

## Goal

`ScriptedHttpResponses` accepts a route body as bytes, and the HTTP/1.1, HTTP/2 and HTTP/3 answers send exactly those bytes, with `Content-Length` equal to their count.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2. The Connect RPC recipe's canned body is binary envelopes, so it must be sent byte for byte with its content type. The ADR-0201 amendment (BL-2609) decides the argument.

Today `ScriptedHttpRoute.Body` is already a `byte[]`, but `ScriptedHttpResponses.Add` takes the body as text and encodes it as UTF-8. Add a bytes form beside it. Keep the text form, and refuse what the text form refuses (a body for 204, 205 or 304; more than 1 MiB), with the same text.

Oracle: upstream curl. The route's wire bytes are the HTTP answer upstream curl reads, and BL-2615 pins them against pinned upstream curl 8.21.0. The unit tests here replay requests through the existing fakes. Use a Connect envelope written from the Connect protocol's documentation as the test body: flags byte 0x00, a 4-byte big-endian length, the message, and the end-of-stream envelope with flags 0x02.

Stand-in: the routes store already resets, snapshots and publishes events (ADR-0201 decision 7). A byte body must survive a snapshot and a restore unchanged.

## Acceptance criteria

- [x] `ScriptedHttpResponses` has a way to add a route with a `ReadOnlyMemory<byte>` (or `byte[]`) body. A test in `ScriptedHttpResponsesTests.cs` shows bytes that are not valid UTF-8 (0x00, 0xFF, 0x80) kept exactly.
- [x] A test in `HttpRequestAnswererTests.ScriptedResponses.cs` answers `POST /connect.v1.Svc/Call` with status 200, `Content-Type: application/connect+proto` and the envelope bytes. The test reads back exactly those bytes and a matching `Content-Length`.
- [x] A byte body past 1 MiB, or one given for 204, 205 or 304, is refused with the same text as a text body.
- [x] Snapshot and restore give back the byte body unchanged (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided the store decodes `body_base64`; the default content type for a byte body (`application/octet-stream`) is applied by BL-2611's store registration, not here.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ScriptedHttpResponses.AddBytesBody adds exact byte bodies; tests for non-UTF-8 bytes, Connect envelope answer, refusals, snapshot; Http library at 100%.
