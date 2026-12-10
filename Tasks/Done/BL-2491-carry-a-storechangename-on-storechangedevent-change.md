---
id: BL-2491
title: Carry a StoreChangeName on StoreChangedEvent.Change
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2466, BL-2490]
touches: []
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2491 — Carry a StoreChangeName on StoreChangedEvent.Change

## Goal

`StoreChangedEvent.Change` is a `StoreChangeName`, so any store can publish a change of its own name, and every host
writes the event's JSON byte for byte as before for the built-in changes.

## Context

ADR-0200 decision 6. In `Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangedEvent.cs`, change `Change` to
`StoreChangeName` and write it with the writer member ADR-0200 names. `PreviousName`'s doc mentions
`StoreChange.Renamed`, so keep that meaning. Publishers across the solution write `StoreChange.X`. BL-2490's
conversion keeps them compiling.

`touches` is empty on purpose: a solution-wide type change runs alone. Test assertions comparing `StoreChange`
members with `.Change` (for example `Assert.AreEqual(StoreChange.Seeded, change.Change)`) may need a mechanical edit
in any test project. That edit is in scope, and no production behaviour elsewhere changes. `Surl.Api`'s
`SurlEventFacts` and the control and MCP writers read `Change` only through `WriteMembers` or equality.

## Acceptance criteria

- [x] `StoreChangedEvent.Change` is typed `StoreChangeName`, and `SurlEventContractTests` passes.
- [x] The event JSON tests of `Surl.Mcp.UnitTests` (`RecordedEventWriter`) and `Surl.Control.UnitTests` (`ControlEventWriter`) pass with expected bytes unchanged.
- [x] A new test shows a `StoreChangedEvent` with the change `event_moved` on the store `calendar` written with those two texts.
- [x] `dotnet build -warnaserror` is clean for the whole solution.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Protocol.Abstractions.UnitLibrary` and every library this task edits, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: the event stream is not on the wire.
- Stand-in: no host needs a switch on change kinds.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 6 (BL-2460): `WriteMembers` writes `change` with `ISurlEventMemberWriter.Name(string, string)` (added by BL-2466); `PreviousName` and `Account` keep their meaning.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. StoreChangedEvent.Change is a StoreChangeName, written with Name; wire output unchanged; tests mechanically updated; Abstractions 0 failing members.
