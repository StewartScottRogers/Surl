---
id: BL-2298
title: Bind again an AMQP 1.0 subscription queue made again before its consume
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2165]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Planning/Decisions/ADR-0146-how-the-amqp-1-0-container-serves-transactions-durable-subscriptions-and-source-filters.md]
requirement: none
created: 2026-11-29
completed: 2026-12-02
---
# BL-2298 — Bind again an AMQP 1.0 subscription queue made again before its consume

## Goal

An AMQP 1.0 durable or shared attach whose subscription queue is deleted and made again with its own
description between the container's bind and its consume is bound and consumed, not refused
`amqp:unauthorized-access`.

## Context

- Found while delivering BL-2165, by reading the code; no test reproduces it yet.
- `Amqp1ContainerConnection.BindAndConsume` binds, then calls `BusConnection.ConsumeSubscriptionQueue`. A
  queue made again between the two, with the same description and no filter yet (another connection with
  the same `container-id` has declared it and not bound it), is refused `AccessDenied` by the consume,
  which takes only a queue bound to exactly its filter. `ConsumeRefusal` answers that
  `amqp:unauthorized-access`.
- For a non-durable shared subscription the refusal then runs `DeleteQueueIfDescribed(..., ifUnused: true)`
  in `DeclareBindAndConsume`, which deletes the other connection's just-declared queue; its bind then
  answers `UnknownQueue` and it declares once more (ADR-0146 Amendment 4 item 5).
- Decide the rule (for example one more declare, bind and consume) as an amendment to ADR-0146 beside
  Amendment 13 item 2, adding that ADR to `touches`. Keep the retries bounded.

## Acceptance criteria

- [x] `Surl.Extended.Protocol.Amqp1.UnitTests`: a durable and a non-durable shared subscription queue made again with its own description and no filter between the bind and the consume is consumed, and its attach takes the next publish.
- [x] A queue left bound to a filter other than the subscription's is still refused `amqp:unauthorized-access`.
- [x] ADR-0146 and the Amqp1 library `CLAUDE.md` state the rule.
- [x] `dotnet build -warnaserror` is clean, the fast tests are green, and `Surl.Extended.Protocol.Amqp1.UnitLibrary` keeps 100% line and branch coverage.

## Notes

- Rule: ADR-0146 Amendment 15 (Amendment 14 was taken). One retry of bind-declaring-once-more and consume after an AccessDenied consume. No filter-changing race hook existed on the bus, so the internal container constructor gained an optional `afterSubscriptionQueueBound` action the tests use to act between bind and consume.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. A subscription queue made again between the bind and the consume is bound and consumed once more; another filter still refuses
