---
id: BL-2461
title: Add the StoreName value type with the well-known name of each StoreKind member
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2460]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreName.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreNameTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2461 — Add the StoreName value type with the well-known name of each StoreKind member

## Goal

`Surl.Protocol.Abstractions` has a public, validated `StoreName` value type, and each of the 13 `StoreKind`
members has its well-known `StoreName`, so later tasks can key stores by an open name.

## Context

ADR-0200 decision 1 (filed by BL-2460) gives the type's exact shape, validation rule and conversion from
`StoreKind`. Add `Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreName.cs`, plus the well-known names
where the ADR puts them. Each well-known name is the `StoreKind` member in snake_case, as
`JsonNamingPolicy.SnakeCaseLower` spells it today (`proxy_accounts`, `tls_srp_accounts`), because the hosts answer
with those spellings (ADR-0164 decision 8, ADR-0195 decision 8).

Do not change `StoreChangedEvent`, `StoreKind`'s existing members or any consumer here. BL-2462 to BL-2466 move the
consumers over.

## Acceptance criteria

- [x] `StoreNameTests` in `Foundation/Surl.Protocol.Abstractions.UnitTests` show a valid name accepted and each invalid shape ADR-0200 lists (empty, uppercase, leading digit, double underscore, trailing underscore, past the maximum length, non-ASCII) refused with the exception the ADR names.
- [x] A test enumerates `Enum.GetValues<StoreKind>()` and shows each member's well-known `StoreName` text equal to `JsonNamingPolicy.SnakeCaseLower.ConvertName(member.ToString())`.
- [x] Tests show equality, hash code and `ToString` are ordinal, and that the conversion from `StoreKind` ADR-0200 decides round-trips for all 13 members.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean, and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Protocol.Abstractions.UnitLibrary`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no byte any server sends changes.
- Stand-in: this name is what a custom store is known by on the event stream and every host.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 1 (BL-2460): `public readonly struct StoreName(string text)`, snake_case, 1 to 32 characters, `ArgumentNullException` for null and `ArgumentException` (parameter `text`) otherwise, `TryCreate`, `Text`, `IsWellKnown`, `TryGetStoreKind`, `implicit operator StoreName(StoreKind)`, static properties for the 13 names (`StoreName.Mail`, `StoreName.TlsSrpAccounts`, ...) and `WellKnown`; `default(StoreName)` has empty `Text` and is refused by every API that takes a store.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. StoreName value type with the 13 well-known names, validated and ordinal, with 100% coverage
