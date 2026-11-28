---
id: BL-2118
title: Test that a rollback returns a kept subscription's acquired AMQP 1.0 delivery to its queue
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Conformance/Extended/Amqp1.md]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2118 — Test that a rollback returns a kept subscription's acquired AMQP 1.0 delivery to its queue

## Goal

A unit test pins that rolling back a transaction returns a delivery acquired from a kept subscription's queue to that
queue, marked redelivered.

## Context

- Found while working BL-2113 (2026-11-28). The `Amqp1:Transactions-4.4.3-1` row of
  `Documentation/Conformance/Extended/Amqp1.md` says this of a kept or non-durable shared subscription's deliveries.
- The rollback tests in `Amqp1ContainerConnectionTests.TransactionalRetirement.cs` cover a queue node's delivery and a
  live topic subscription's only. `RollBack` in `Amqp1ContainerConnection.Transactions.cs` takes the same path for a
  subscription queue's delivery, because it has a queue delivery tag.

## Acceptance criteria

- [x] A test in `Surl.Extended.Protocol.Amqp1.UnitTests` acquires a kept subscription's delivery in a transaction, rolls it back, and asserts the message is ready in the subscription's queue and marked redelivered.
- [x] The `Amqp1:Transactions-4.4.3-1` row names that test under "Covered by".

## Notes

- Test: `Amqp1ContainerConnectionTests.ServeAsync_RollBackOfAcquiredKeptSubscriptionDelivery_ReturnsItToTheSubscriptionsQueueRedelivered`.
  No production code changed.
- It reads the queue while the connection is still open, once the discharge is answered. Reading after the connection
  ends proves nothing: the bus returns an unsettled delivery at that point whether or not the rollback did.
- Checked that it fails (ready count 0, expected 1) with `RollBack`'s `ReturnToQueue(delivery)` call temporarily
  removed; the call was restored.
- Gates: build 0 warnings, format check clean, fast tests green (`Surl.Extended.Protocol.Amqp1.UnitTests` 993 passed).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A unit test pins that a rollback returns a kept subscription's acquired AMQP 1.0 delivery to its queue, marked redelivered
