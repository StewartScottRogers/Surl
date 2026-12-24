---
id: BL-2991
title: Give a store change made over CoAP the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary]
requirement: none
created: 2026-12-24
completed:
---
# BL-2991 — Give a store change made over CoAP the ID of its exchange

## Goal

A test can tie a store change to the CoAP request that made it.

## Context

Surly's report 5 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md): with `Surl.Api`, a `PUT` over `http` records a `StoreChangedEvent` with `ExchangeId` 1, and the same `PUT` over `coap` records null, while its `ExchangeStartedEvent` has 1. Not yet reproduced here. Find how the HTTP servers give the store the exchange ID and why CoAP does not, then check whether any other protocol server that writes to a store has the same gap.

## Acceptance criteria

- [ ] A test that failed before the fix shows a CoAP `PUT`, `POST` and `DELETE` recording store changes with the ID of their exchange.
- [ ] Every other protocol server that writes to a shared store has been checked, and each gap is fixed or filed as a task.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
