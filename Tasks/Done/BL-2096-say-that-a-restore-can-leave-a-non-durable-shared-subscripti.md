---
id: BL-2096
title: Say that a restore can leave a non-durable shared subscription queue after its last link
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2051]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2096 — Say that a restore can leave a non-durable shared subscription queue after its last link

## Goal

The AMQP 1.0 library's comments say when a non-durable shared subscription queue outlives its last link.

## Context

- Found by the code review of BL-2051 (2026-11-28). ADR-0146 Amendment 8: a restore that changes a queue's
  description ends its consumers and keeps the queue, so a link ended that way no longer takes an auto-delete
  queue with it.
- `Amqp1SubscriptionQueue.cs` and `Amqp1ContainerConnection.Subscriptions.cs` in
  `Surl.Extended.Protocol.Amqp1.UnitLibrary` say the bus removes such a queue with its last link; check the
  library's `CLAUDE.md` for the same statement. Comments and documents only, no behaviour change.

## Acceptance criteria

- [x] No comment or document in `Surl.Extended.Protocol.Amqp1.UnitLibrary` says without exception that the bus removes a non-durable shared subscription queue with its last link; each names the restore of ADR-0146 Amendment 8.
- [x] `dotnet build -warnaserror` is clean and the fast tests are green.

## Notes

- Edited the comments directly rather than through `align-and-document`: five comment and document
  statements in three files.
- Each statement also names Amendment 9: `EndConsumersIfQueueBecomesAnother` in `Surl.MessageBus` ends the
  consumers for changed flags too, so naming Amendment 8 and the description alone would be incomplete.
- Left as they are: `IsPersistent`'s summary (the policy's lifetime, no claim about the bus), the retry
  comment in `MakeQueueAndConsume` (the last link "may end" between two calls) and the dynamic-node
  statements (not subscription queues).
- 2026-11-28: `dotnet build -warnaserror` 0 warnings; fast tests 31026 passed, 3 skipped, 0 failed in 83
  assemblies; `dotnet format --verify-no-changes` clean on the two `.cs` files.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The AMQP 1.0 library's comments and CLAUDE.md say a restore that changes a queue's description or flags can leave a non-durable shared subscription queue after its last link
