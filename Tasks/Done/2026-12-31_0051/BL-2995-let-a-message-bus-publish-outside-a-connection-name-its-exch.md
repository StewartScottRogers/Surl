---
id: BL-2995
title: Let a message bus publish outside a connection name its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2995 — Let a message bus publish outside a connection name its exchange

## Goal

A server can publish to the message bus without a connection and have the change name its exchange.

## Context

Found by BL-2991. BL-869 gave `MessageBus.Connect(account, exchange)` a `BusExchange`, but `Publish(message)`, `Publish(message, account)`, `PublishToQueue` and `CreateLog` take none, so a change made through them carries a null `ExchangeId` (ADR-0124 decisions 1 and 4). Consider a `BusExchange` built from an `ExchangeContext` in `Protocols/Messaging/Surl.MessageBus.UnitLibrary`, so each server does not format the listen URL itself. BL-2996 to BL-3000 use these forms.

## Acceptance criteria

- [x] A named test that failed before the change shows `Publish`, `PublishToQueue` and `CreateLog`, given an exchange, publishing `StoreChangedEvent` with its ID, and the forms without one still publishing null.
- [x] A named test shows an out-of-space `FaultPoint` from those forms carrying the exchange ID, listen URL and scheme.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Seam for BL-2996 to BL-3000: `BusExchange.Of(ExchangeContext)`; `MessageBus.Publish(message, account, exchange)`,
  `PublishToQueue(queue, message, account, exchange)`, `PublishToQueue(queue, message, account, onlyWhenConsumed, exchange)`
  (AMQP 0-9-1 `immediate`), `CreateLog(topic, exchange)`; connections keep `Connect(account, exchange)`, and
  `BusConnection.Exchange` is now settable.
- The setter is for BL-2996: an MQTT 5 kept session's `BusConnection` outlives its exchange, so the connection that
  takes the session up sets `Exchange`, and it is set to null when none serves it.
- Tests are in `MessageBusExchangeNamingTests`. Before the change they failed by not compiling (the forms did not
  exist); there was no running behaviour to fail.
- Coverage measured with the solution's collector: Surl.MessageBus.UnitLibrary 100% line, 100% branch (whole library,
  747 tests).
- Outside `touches`: one doc `cref` in `KafkaCreateTopicsAnswerer` now says `CreateLog(string)`, which the new overload
  had made ambiguous (CS0419). No code there changed.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A message bus publish, queue send or log creation outside a connection names its exchange, and a kept connection can be given the one it serves now
