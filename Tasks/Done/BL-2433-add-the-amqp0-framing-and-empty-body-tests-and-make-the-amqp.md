---
id: BL-2433
title: Add the Amqp0 framing and empty-body tests and make the Amqp0 wire and idle rows say what is asserted
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2432]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Documentation/Conformance/Extended/Amqp0.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2433 — Add the Amqp0 framing and empty-body tests and make the Amqp0 wire and idle rows say what is asserted

## Goal

Five `Amqp0.md` wire and connection rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **Wire-4.2.3-3** "above 4096 before `tune-ok` ... no bytes": add `ServeAsync_FrameAbove4096BeforeTuneOk_ClosesWithNoBytes` (only the `connection.start` is written).
2. **Wire-4.2.6-1** "a body size of 0 has no body frame": add `Publish_EmptyBody_IsStoredWithNoBodyFrame` and `Get_EmptyBody_IsAnsweredWithNoBodyFrame`.
3. **Wire-4.2.4-1**: also cite `Method_ArgumentsThatDoNotDecode_IsClosedWith502NamingIt` (`Amqp0BrokerConnectionTests.Channels.cs:62-68`).
4. **Basic-delivery-tag-1**: cite the tests asserting per-channel restart (`Consuming.cs:159-161`, `:242`).
5. **Surl-Idle-1** "No frame for `--idle-timeout` ... heartbeats or not": the test cancels the token by hand. Re-word to "An exchange the engine cancels for the idle timeout, `--max-time` or shutdown after `open-ok` is `connection.close` 320", or add a clock-driven test with and without heartbeats.

## Acceptance criteria

- [x] The tests of items 1 and 2 exist, pass and are cited.
- [x] Wire-4.2.4-1, Basic-delivery-tag-1 and Surl-Idle-1 claim only what their cited tests assert.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Amqp0 framing and empty-body tests added; Wire-4.2.3-3, 4.2.4-1, 4.2.6-1, Basic-delivery-tag-1 and Surl-Idle-1 rows claim only what their tests assert
