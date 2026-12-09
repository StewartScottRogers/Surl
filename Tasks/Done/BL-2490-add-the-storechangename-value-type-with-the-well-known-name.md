---
id: BL-2490
title: Add the StoreChangeName value type with the well-known name of each StoreChange member
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2460]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangeName.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreChangeNameTests.cs]
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2490 — Add the StoreChangeName value type with the well-known name of each StoreChange member

## Goal

`Surl.Protocol.Abstractions` has a public, validated `StoreChangeName` value type, and each of the 19 `StoreChange`
members has its well-known name, so a custom store can publish a change Surl has no member for (for example a
calendar's `event_moved`).

## Context

ADR-0200 decision 6 gives the shape, validation (the `StoreName` snake_case rule unless the ADR says otherwise) and
the conversion from `StoreChange`. Each well-known name is the member in snake_case, as the hosts write it today
through `ISurlEventMemberWriter.Choice` (for example `account_added`, `metadata_stored`, `made_read_only`). Model it
on BL-2461's `StoreName`. Do not change `StoreChangedEvent` here: BL-2491 does.

## Acceptance criteria

- [x] `StoreChangeNameTests` show a valid name accepted and each invalid shape ADR-0200 lists refused with its exception.
- [x] A test enumerates `Enum.GetValues<StoreChange>()` and shows each member's well-known name equal to `JsonNamingPolicy.SnakeCaseLower.ConvertName(member.ToString())`.
- [x] Tests show ordinal equality, hash code and `ToString`, and the conversion from `StoreChange` round-trips for all 19 members.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Observable": a new store family's own changes are named on the stream.

## Log

- 2026-12-09: Created.
- 2026-12-09: Touches narrowed to its two new files so it runs beside BL-2461 (coordinator); write the snake_case rule inside StoreChangeName, do not extract a helper shared with StoreName, and edit no other file in the project.
- 2026-12-09: ADR-0200 decision 6 (BL-2460): `StoreChangeName` has the shape and rule of `StoreName` (snake_case, 1 to 32 characters, `TryCreate`, `Text`, `IsWellKnown`, `TryGetStoreChange`, implicit conversion from `StoreChange`, `WellKnown`, a static property per member such as `StoreChangeName.MadeReadOnly`).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. StoreChangeName built: snake_case rule, 19 well-known names, conversion from StoreChange, full tests, 100% coverage.
