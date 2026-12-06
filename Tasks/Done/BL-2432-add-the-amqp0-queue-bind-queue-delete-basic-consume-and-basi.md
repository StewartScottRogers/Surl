---
id: BL-2432
title: Add the Amqp0 queue.bind, queue.delete, basic.consume and basic.reject refusal tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Documentation/Conformance/Extended/Amqp0.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2432 — Add the Amqp0 queue.bind, queue.delete, basic.consume and basic.reject refusal tests

## Goal

Four `Amqp0.md` method rows are proved in every case they name.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. BL-2433 edits other rows of the same matrix after this one.

1. **Queue-bind-1**: add `QueueBind_ExclusiveQueueOfAnotherConnection_ClosesTheChannelWith405` (expect a 405 channel close, class 50 method 20) and `QueueBind_EmptyName_BindsTheLastDeclaredQueue`.
2. **Queue-delete-1**: add `QueueDelete_Missing_ClosesTheChannelWith404` (50/40) and `QueueDelete_IfUnusedWithAConsumer_ClosesTheChannelWith406` (`PRECONDITION_FAILED - queue in use`).
3. **Basic-consume-2**: add `Consume_OnAnExclusivelyConsumedQueue_ClosesTheChannelWith403` (60/20).
4. **Basic-reject-1**: add `Reject_UnknownDeliveryTag_ClosesTheChannelWith406` (60/90).

Use the exact reply texts the code writes; read them from the production code rather than guessing.

## Acceptance criteria

- [x] The six tests above exist, pass and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Six Amqp0 refusal tests added and cited; 32364 fast tests pass
