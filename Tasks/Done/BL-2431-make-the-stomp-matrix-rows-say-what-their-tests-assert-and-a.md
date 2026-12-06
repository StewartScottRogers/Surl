---
id: BL-2431
title: Make the Stomp matrix rows say what their tests assert and add the four missing Stomp tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Documentation/Conformance/Extended/Stomp.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2431 — Make the Stomp matrix rows say what their tests assert and add the four missing Stomp tests

## Goal

Five `Stomp.md` rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first.

1. **STOMP12-Frames-5**: only `FLY` is sent. Add data rows to `Frame_BreakingARoutingRule_IsAnsweredErrorAndClosed` for client-sent `CONNECTED`, `RECEIPT`, `ERROR` and lower-case `send`, each `ERROR` `Unknown command`; cite it and the client-`MESSAGE` test at `StompServerConnectionTests.Refusals.cs:37`.
2. **STOMP12-Frames-4** pipelined frames answered in order: add `ServeAsync_PipelinedFramesWithReceipts_AreAnsweredInOrder` (two SENDs with receipts in one write; RECEIPT r1 then r2).
3. **STOMP12-Connect-1**: also cite `ServeAsync_NoCommonVersion_IsVersionErrorAndClosed` (`StompServerConnectionTests.cs:97-112`) for the 1.0 half.
4. **Surl-Login-2** "after the refusal delay": re-word to the policy's refusal delay (Surl.Authentication).
5. **STOMP12-Size-1**: add a data row to `ReadFrameAsync_LineOverTheLimit_IsHeaderLineTooLong` with an over-long command line.

## Acceptance criteria

- [x] The tests of items 1, 2 and 5 exist, pass and are cited.
- [x] STOMP12-Connect-1 and Surl-Login-2 claim only what their cited tests assert.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Stomp matrix rows assert what their tests prove; 6 data rows and 1 test added, all fast tests green (32385 passed)
