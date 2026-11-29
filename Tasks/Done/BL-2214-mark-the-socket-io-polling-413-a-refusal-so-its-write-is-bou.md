---
id: BL-2214
title: Mark the Socket.IO polling 413 a refusal so its write is bounded by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2212]
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2214 — Mark the Socket.IO polling 413 a refusal so its write is bounded by one second

## Goal

The Socket.IO long-polling `413` for a body past `maxPayload` is a refusal, so `Http1AnswerWriter` (`Surl.HttpServing`) gives up on it one second after the violation, and when it is written in time it keeps today's bytes and closing behaviour.

## Context

Split from BL-2195, whose run timed out. `SocketIoPollingAnswerer.AnswerEnd` answers `413` with `answers.Empty`, whose `IsRefusal` is false, so `Http1AnswerWriter` gives it no deadline. The fix is `answers.Empty(request, HttpStatus.ContentTooLarge) with { IsRefusal = true }`. Do not change any other `answers.Empty` caller, and change nothing in `Surl.HttpServing`: its note, "The 413 was not written within its 1-second write deadline; the connection is closed without it.", already exists in `Http1AnswerWriter.cs`. `TooLarge()` becomes a `SocketIoSessionEnd.LimitClose`, which BL-2212 adds. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017. Start with the failing test. If it passes on unchanged code, close the task with no production change and say so in Notes. Stand-in: a test with a stalled poller sees the exchange end at the deadline. Nothing new to seed, reset or publish.

Taking the stash: BL-2195's run left its work in the stash whose message is `darkfactory BL-2195 20261128-164916`. Find its index N with `git stash list` by matching that message (N moves as other stashes come and go). Never apply, pop or drop it. Take a tracked file with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`. Take these files whole: `Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoPollingAnswerer.cs` and `Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests/SocketIoPollingAnswererTests.cs`. The tests file has `Post_BodyPastMaxPayload_Writes413WithNoBodyAndConnectionClose` for HTTP/1.1 and HTTP/1.0, and `Post_BodyPastMaxPayloadWithWritesHeld_GivesUpOnThe413AfterOneSecond`. Those tests use `UnitTestDuplexConnection.IsAborted`, which BL-2212 adds. The stash was never built or tested: treat it as a draft.

## Acceptance criteria

- [x] A test shows the same for the polling 413: with writes held, the exchange ends once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with the exchange-log note that the deadline passed, and the session is gone.
- [x] The existing close and 413 tests still send the same bytes and close as before, and a test pins the 413's exact bytes (`Content-Length: 0`, `Connection: close`) for HTTP/1.1 and HTTP/1.0.
- [x] No other `answers.Empty` caller changes.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: the failing test first, then `with { IsRefusal = true }` on the polling 413 and `TooLarge()` as a `LimitClose`. The change is two lines, so no separate architect or review agents ran; no upstream-curl conformance applies to an extended server (ADR-0083).
- The BL-2195 stash was not read: the lane was denied the command that lists stashes (as in BL-2212). Both files were changed from this description instead; the stash is untouched.
- `Post_BodyPastMaxPayloadWithWritesHeld_GivesUpOnThe413AfterOneSecond` failed on the unchanged code (the exchange never ended), so the production change was needed.
- `TooLarge()` as a `LimitClose` shows on the wire in one case: a POST begun on polling whose body passes the limit after the upgrade. `ProbeThenServeAsync_PollingBodyPastMaxPayloadAfterTheUpgrade_GivesUpOnTheCloseAfterOneSecond` pins it. A POST that fails during the probe writes no Close.
- No new ADR: ADR-0006 section 5 already gives refusals the one-second write deadline.

## Log

- 2026-11-28: Created (split from BL-2195).
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The Socket.IO polling 413 is a refusal: its write is given up on after one second, and written in time it sends the same bytes and closes
