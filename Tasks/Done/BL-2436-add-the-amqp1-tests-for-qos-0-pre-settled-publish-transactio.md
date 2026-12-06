---
id: BL-2436
title: Add the Amqp1 tests for QoS 0 pre-settled publish, transaction order and the subscription queue name
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2435]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Conformance/Extended/Amqp1.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2436 — Add the Amqp1 tests for QoS 0 pre-settled publish, transaction order and the subscription queue name

## Goal

Three `Amqp1.md` messaging rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **Messaging-3.4.2-1** pre-settled at QoS 0: add `ServeAsync_PreSettledMessage_IsPublishedAtQosZero` through the connection (assert `BusQualityOfService.AtMostOnce`).
2. **Transactions-4.3-1** "in posting order": `Transactions.cs:106-119` posts two identical bodies. Post two distinct bodies and assert the order they are read back.
3. **Messaging-3.5.5-1**: the expected queue name is computed by the function under test. Add a test pinning `"surl-subscription-" + lower-hex SHA-256 of "<container-id>\0<link name>"`, and a `durable: 2` attach whose answer's durable is 1 (`configuration`).

## Acceptance criteria

- [x] The tests of items 1 to 3 exist, pass and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Amqp1 rows Messaging-3.4.2-1, Transactions-4.3-1 and Messaging-3.5.5-1 now cite tests that pin QoS 0, posting order and the queue name hash
