---
id: BL-2299
title: Leave an undescribed queue unbound when it takes an AMQP 1.0 subscription queue's name
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2165]
touches: [Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Planning/Decisions/ADR-0146-how-the-amqp-1-0-container-serves-transactions-durable-subscriptions-and-source-filters.md]
requirement: none
created: 2026-11-29
completed: 2026-12-02
---
# BL-2299 — Leave an undescribed queue unbound when it takes an AMQP 1.0 subscription queue's name

## Goal

An AMQP 1.0 attach whose subscription queue is replaced between the declare and the bind by a queue with
no subscription description adds no topic binding to that queue.

## Context

- Found by the code review of BL-2165, by reading the code; no test reproduces it yet. The behaviour is
  older than BL-2165.
- `NamedQueue.TakesBinding` takes any filter on a queue with no description, so the container's
  `BindQueue` (`Amqp1ContainerConnection.BindQueueDeclaringOnceMoreIfRefused`) succeeds on it. The
  consume then answers `QueueDescriptionDiffers` (`amqp:resource-locked`) and the queue stays, now bound
  to the subscription's filter. Its owner, who was judged for no `sub` on that filter, receives what is
  published on it.
- The bus has no bind that asks for a description, so this likely needs one on `BusConnection`, judged
  under the lock the bindings change under, and an amendment to ADR-0146 beside Amendment 13.

## Acceptance criteria

- [x] `Surl.Extended.Protocol.Amqp1.UnitTests`: a subscription queue replaced between the declare and the bind by a queue with no description is refused `amqp:resource-locked`, stays, and takes no later publish on the subscription's topic.
- [x] `Surl.MessageBus.UnitTests` covers the bus operation that refuses the bind, if one is added.
- [x] A client's `BindQueue` on a queue with no description behaves as before (existing bus tests unchanged and green).
- [x] ADR-0146 and the two libraries' `CLAUDE.md` state the rule.
- [x] `dotnet build -warnaserror` is clean, the fast tests are green, and both libraries keep 100% line and branch coverage.

## Notes

- Added `BusConnection.BindSubscriptionQueue` (description judged under the binding lock); the container uses it for both binds. ADR-0146 Amendment 16.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Subscription bind asks for the description; ADR-0146 Amendment 16
