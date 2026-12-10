---
id: BL-2496
title: Filter the control endpoint's events by store-change name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2491, BL-2463]
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests]
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2496 — Filter the control endpoint's events by store-change name

## Goal

`GET /v1/events` and `GET /v1/events/wait` take a `change` query key, so a test suite not written in .NET finds
store changes by their change name, a custom store's included, as `SurlEventQuery.Change` (BL-2492) does for .NET.

## Context

ADR-0200 decision 6 decides the control endpoint gains the `change` filter. Files: `ControlEventQuery.cs`,
`ControlEventRequests.cs` (reads the key, as `store` is read), `ControlEventLog.cs` and `ControlEventLogView.cs` (the
match). `StoreChangedEvent.Change` is a `StoreChangeName` after BL-2491. The key accepts any valid change name
(the `StoreChangeName` rule); a valid name no event carries matches nothing. An invalid name is `400 bad_request`
with the text `change must be a lower-case name of letters, digits and single underscores`. Every filter given must
match; leaving `change` out keeps today's answers byte for byte. Update `Application/Surl.Control.UnitLibrary/CLAUDE.md`
and the XML docs where they list the filters.

## Acceptance criteria

- [x] A test publishes `seeded` and `reset` on `mail` and on a custom store `calendar` and shows `GET /v1/events?store=calendar&change=seeded` answers exactly the one matching event, and `change=event_moved` answers none.
- [x] A test shows `GET /v1/events/wait?change=seeded` returns the first matching event.
- [x] A test shows `change=Seeded` and `change=` answered `400 bad_request` with ADR-0200's text.
- [x] Every existing control event test passes with expected bytes unchanged.
- [x] `dotnet build Application/Surl.Control.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- Filed by BL-2460 (ADR-0200 decision 6). The `--aihelp control` text for the key is BL-2493's.

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. GET /v1/events and /v1/events/wait filter by the change query key
