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
completed:
---
# BL-2995 — Let a message bus publish outside a connection name its exchange

## Goal

A server can publish to the message bus without a connection and have the change name its exchange.

## Context

Found by BL-2991. BL-869 gave `MessageBus.Connect(account, exchange)` a `BusExchange`, but `Publish(message)`, `Publish(message, account)`, `PublishToQueue` and `CreateLog` take none, so a change made through them carries a null `ExchangeId` (ADR-0124 decisions 1 and 4). Consider a `BusExchange` built from an `ExchangeContext` in `Protocols/Messaging/Surl.MessageBus.UnitLibrary`, so each server does not format the listen URL itself. BL-2996 to BL-3000 use these forms.

## Acceptance criteria

- [ ] A named test that failed before the change shows `Publish`, `PublishToQueue` and `CreateLog`, given an exchange, publishing `StoreChangedEvent` with its ID, and the forms without one still publishing null.
- [ ] A named test shows an out-of-space `FaultPoint` from those forms carrying the exchange ID, listen URL and scheme.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
