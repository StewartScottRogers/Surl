---
id: BL-2159
title: Close a refused connection without a reset when writing its refusal throws
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2159 — Close a refused connection without a reset when writing its refusal throws

## Goal

A connection refused for a connection limit is never aborted by the serving engine: when its refusal writer throws, the engine notes why and closes it gracefully. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2143 re-states NFR-017.

## Context

Found while working BL-2120 (2026-11-28). ADR-0006 section 5 says every limit hit is a graceful close and surl "never resets a connection for a limit; `Abort` stays for a peer that broke the protocol". `ServingEngine.RefuseAsync` in `Foundation/Surl.Core.UnitLibrary/ServingEngine.cs` calls `connection.Abort()` and notes "the connection was reset" when the writer fails for a reason other than the deadline or shutdown. Instead, complete the writes (best effort, bounded by `ServingEngine.RefusalWriteDeadline` on the injected `TimeProvider`, a failure there ignored) and dispose, as ADR-0004 section 2 describes; the note still names the exception and says what was done. The tests `ServeAsync_RefusalWriterThatThrows_HasTheConnectionAbortedAndClosed` and `ServeAsync_RefusalWriterThatThrows_NotesWhyTheConnectionWasReset` in `ServingEngineTests.Limits.cs` pin the old behaviour and are renamed to match. Stand-in: a test using a connection limit sees the same graceful close however the refusal write went; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test in `ServingEngineTests.Limits.cs` shows a refusal writer that throws leaves the connection not aborted, its writes completed and the connection disposed.
- [x] A test shows the note outside the exchange names the exception type and message and no longer says the connection was reset.
- [x] A test shows a connection whose completion of writes also throws, or never completes within the deadline, is still disposed and not aborted.
- [x] The XML or code comment on `RefuseAsync` describes the new behaviour, and `Foundation/Surl.Core.UnitLibrary` has no statement left that a refused connection is aborted.
- [x] `dotnet build Foundation/Surl.Core.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: `RefuseAsync` no longer calls `Abort`. When the writer throws anything but an
  `OperationCanceledException`, it notes "... could not be written (<type>: <message>); closing the
  connection gracefully.", completes the writes with any failure ignored, then disposes as before.
- Completing the writes gets a `RefusalWriteDeadline` of its own, not what the writer left of the
  first: a writer that threw late would otherwise leave no time to complete them. A refused
  connection is so held for at most two deadlines (after the settle delay).
- `WriteRefusalWithinDeadlineAsync` is renamed `WaitWithinRefusalDeadlineAsync`, since it now also
  bounds the completion of writes (`ServingEngine.Datagrams.cs` calls it too).
- Tests: the two old reset tests are renamed and two added; all four failed before the change. The
  new fake `WriteCompletionScriptedConnection` scripts and records the completion of writes.
- No ADR: this brings the engine in line with ADR-0006 section 5. No conformance run: no byte sent
  changes, and upstream curl cannot make a refusal writer throw.
- Verified: `dotnet build -warnaserror` 0 warnings, `dotnet format --verify-no-changes` exit 0, all
  fast tests pass (`Surl.Core.UnitTests` 350). Coverage was not re-measured; the change removes the
  `Abort` call and adds no branch. Code review found no behaviour defect, two comment wordings,
  both fixed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A refused connection whose refusal write throws is noted, has its writes completed within the refusal deadline and is closed gracefully, never reset.
