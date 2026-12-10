---
id: BL-2513
title: Filter surl-mcp's event tools by change through SurlEventQuery.Change
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2492, BL-2497]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2513 — Filter surl-mcp's event tools by change through SurlEventQuery.Change

## Goal

`get_events` and `wait_for_event` pass their `change` argument to Surl.Api as `SurlEventQuery.Change`, so surl-mcp and
a .NET test filter store changes by one rule.

## Context

- BL-2497 (86039870b) added `change` to the two tools before `SurlEventQuery` had a change field, so
  `EventToolFilter.Matches` checks it itself.
- BL-2492 (0147ea5a3) then added `SurlEventQuery.Change` (`StoreChangeName?`) in `Application/Surl.Api/SurlEventQuery.cs`.
- Start in `Application/Surl.Mcp.UnitLibrary/EventToolFilter.cs`.

## Acceptance criteria

- [x] `EventToolFilter` sets `SurlEventQuery.Change` from `change`, and `Matches` no longer checks a change itself;
      `EventToolFilter.Change` is deleted if nothing else reads it.
- [x] The `change` tests in `Application/Surl.Mcp.UnitTests/StoreEventFilterTests.cs` pass unchanged, and the tools' error
      text for an invalid name is unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Mcp.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: one filter rule for every host means a test gets the same events from surl-mcp as from Surl.Api.

## Log

- 2026-12-09: Created by the coordinator: BL-2492 and BL-2497 landed in parallel with two change filters.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. surl-mcp's change filter now goes through SurlEventQuery.Change
