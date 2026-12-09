---
id: BL-2492
title: Filter Surl.Api's events by any registered store name and by store-change name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2464, BL-2491]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: FR-060
created: 2026-12-09
completed:
---
# BL-2492 — Filter Surl.Api's events by any registered store name and by store-change name

## Goal

A .NET test finds and waits for events and exchanges by any store name, a custom one included, and by store-change
name through `SurlEventQuery`.

## Context

ADR-0200 decision 6, ADR-0164 decision 8, ADR-0124 decision 1. `SurlEventQuery` (`Application/Surl.Api/SurlEventQuery.cs`)
has `Store` (`StoreKind?`, unchanged), the new `StoreName` (`StoreName?`, BL-2464) and `Name`. Add the change filter ADR-0200 names, for example
`Change` (`StoreChangeName?`). Wire it through `SurlEventFacts.cs` (events) and `ExchangeFacts.cs` (an exchange
matches when one of its store changes matches, as `Store` does). Every filter given must match, and leaving the new
one unset keeps today's behaviour. Update the XML example at the top of `SurlEventQuery.cs`.

ADR-0200 says whether the control endpoint and `surl-mcp` gain the same `change` filter. If it says yes, file those
tasks from this run rather than widening this one.

## Acceptance criteria

- [ ] A test publishes `Seeded` and `Reset` on `mail` and on a custom store `calendar`, and shows `StoreName = new StoreName("calendar")` with `Change = seeded` finds exactly the one matching event.
- [ ] A test shows an exchange query with `Change` set matches an exchange whose store change matches, and not one whose does not.
- [ ] Existing `SurlEventQuery`, `WaitForEvent` and exchange-query tests pass unchanged.
- [ ] `dotnet build Application/Surl.Api -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test asserts "the calendar store saw `event_moved`" without a custom listener.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decisions 1 and 6 (BL-2460): the filter is `SurlEventQuery.Change` (`StoreChangeName?`) beside `Store` (`StoreKind?`, unchanged) and the new `StoreName` (`StoreName?`, BL-2464); the control endpoint and `surl-mcp` do gain the `change` filter, filed as BL-2496 and BL-2497, so this task does not widen.
