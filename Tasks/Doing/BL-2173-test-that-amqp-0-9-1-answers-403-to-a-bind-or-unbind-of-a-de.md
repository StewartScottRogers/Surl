---
id: BL-2173
title: Test that AMQP 0-9-1 answers 403 to a bind or unbind of a described queue
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2173 — Test that AMQP 0-9-1 answers 403 to a bind or unbind of a described queue

## Goal

A test pins what an AMQP 0-9-1 client sees when it tries to change a subscription queue's bindings.

## Context

- ADR-0146 Amendment 13 item 4: `queue.unbind` of a described queue from `amq.topic`, and `queue.bind`
  there of a filter the queue does not have, are answered `403` (`ACCESS_REFUSED`), the channel closing.
- BL-2164 built the bus refusal (`MessageBusOutcome.AccessDenied`). The broker maps it in
  `Amqp0BrokerConnection.BindQueue` (`Amqp0BrokerConnection.Exchanges.cs`) through its existing refusal
  table, and no test covers a described queue there.
- A test host makes the queue: a `BusConnection` that declares it with a subscription description and
  binds one filter.

## Acceptance criteria

- [ ] `Surl.Extended.Protocol.Amqp0.UnitTests`: `queue.unbind` of a described queue from `amq.topic` closes the channel with 403.
- [ ] `Surl.Extended.Protocol.Amqp0.UnitTests`: `queue.bind` there of a second filter closes the channel with 403, and a bind of the filter the queue has is answered `queue.bind-ok`.
- [ ] `dotnet build -warnaserror` is clean and the fast tests are green.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
