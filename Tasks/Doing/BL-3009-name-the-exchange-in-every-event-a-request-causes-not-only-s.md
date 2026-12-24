---
id: BL-3009
title: Name the exchange in every event a request causes, not only store changes
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3009 — Name the exchange in every event a request causes, not only store changes

## Goal

Every event on the stream that a client's request causes carries the ID of its exchange.

## Context

Found by BL-3006 on 2026-12-24: the DPoP "token bound" event (`OAuth2DpopBinding.PublishTokenBound`) has a null `ExchangeId` although a token request causes it. The searches of BL-3003 and BL-3006 looked at `StoreChangedEvent` only; the other event types have not been checked. Add to `touches` what the check finds.

## Acceptance criteria

- [ ] A named test that failed before the fix shows the DPoP event carrying the ID of its token request.
- [ ] The Notes list every event type with an `ExchangeId` and, for each place that publishes it with null, whether a request causes it.
- [ ] Each gap that list shows is fixed with a test, or filed as a task.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
