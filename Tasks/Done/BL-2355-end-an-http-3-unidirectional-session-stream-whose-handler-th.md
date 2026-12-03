---
id: BL-2355
title: End an HTTP/3 unidirectional session stream whose handler throws and note it in the exchange log
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2327]
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests, Documentation/Planning/Decisions/ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2355 — End an HTTP/3 unidirectional session stream whose handler throws and note it in the exchange log

## Goal

A handler that throws while serving a client unidirectional stream claimed by an extended `CONNECT` registration gets that stream stopped with `STOP_SENDING` `H3_INTERNAL_ERROR` (0x0102) and one exchange log note naming the exception, and the connection carries on.

## Context

Found in BL-2327, which covers request (bidirectional) streams only (`Http3RequestStreamServer`, ADR-0198 decision 4 and amendments 1 and 2). `Protocols/Http/Surl.Http3.UnitLibrary/Http3ConnectionServer.cs` `ServeOtherStreamAsync` hands the stream to `IHttp3ExtendedConnectHandler.ServeStreamWithoutSessionAsync`; `RunAsync` catches no other exception, so such a throw faults its task with no note. Critical control and QPACK streams keep their connection errors.

## Acceptance criteria

- [x] An `Http3ConnectionServerTests` test with a handler that throws `InvalidOperationException` for a unidirectional stream of its registered type shows `STOP_SENDING` 0x0102 on that stream and no `CONNECTION_CLOSE`.
- [x] The same test asserts an exchange log note with the exception type, message and stream ID, worded so `LevelledExchangeLogFactory` writes it at error level.
- [x] `dotnet build Protocols/Http/Surl.Http3.UnitLibrary -warnaserror` is clean; 100% line and branch coverage; no new test needs `TestCategory=Integration`.

## Notes

- `Http3ConnectionServer` catches the throw around the hand-over and sends `STOP_SENDING`
  `H3_INTERNAL_ERROR`; the cut-off rule is shared with `Http3RequestStreamServer.IsCutOff`.
- Decided under delegation (ADR-0198 amendment 3): the note reuses the "reset a stream because the
  protocol server threw" sentence, so it is written at error level without changing
  `Surl.Output`; with nothing left to stop it is the "sent no INTERNAL_ERROR although" sentence.
- Added the ADR-0198 file to `touches` for that amendment; no task in Doing names it.
- The tests use client stream 6 with no QPACK streams opened: the server allows three client
  unidirectional streams.
- Plan stages were done in the session: the change is one method pair in one library.
- `Measure-CodeQuality.ps1 -Library Surl.Http3.UnitLibrary`: 0 failing members.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. HTTP/3 ends a unidirectional session stream whose handler throws
