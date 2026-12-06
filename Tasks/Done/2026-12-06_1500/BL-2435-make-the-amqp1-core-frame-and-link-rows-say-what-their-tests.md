---
id: BL-2435
title: Make the Amqp1 core frame and link rows say what their tests assert and add their missing tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2434]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Conformance/Extended/Amqp1.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2435 — Make the Amqp1 core frame and link rows say what their tests assert and add their missing tests

## Goal

Five `Amqp1.md` core rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **Core-2.4.1-4 (stale)**: before `open` an oversize frame (limit 512) closes with no bytes (`Amqp1ContainerConnection.Open.cs:56-58`, test `Amqp1ContainerConnectionTests.cs:432-445`). Re-word: `framing-error` after `open`, no bytes before it. Add a test that the body of an oversize frame is not read.
2. **Core-2.7.5-1**: re-word to `flow`, `transfer` or `detach` (a `disposition` names delivery ids, as the cell says).
3. **Core-2.3.2-1**: add `ServeAsync_EmptyFrameBeforeTheIdleTimeout_KeepsTheConnectionOpen` on the `ManualTimeProvider`.
4. **Core-2.6.12-1**: in `Amqp1ContainerConnectionTests.Transfers.cs:58-76`, also assert the handle, distinct non-empty delivery tags and message-format 0.
5. **Core-2.8.2-1**: add a sender-settle-mode 2 (`mixed`) data row asserting `Settled` is false.

## Acceptance criteria

- [x] Core-2.4.1-4 and Core-2.7.5-1 say what their tests assert.
- [x] The tests of items 1, 3, 4 and 5 exist, pass and are cited.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Amqp1 Core-2.4.1-4, 2.7.5-1, 2.3.2-1, 2.6.12-1 and 2.8.2-1 rows say what their tests assert; 3 tests added, 2 extended
