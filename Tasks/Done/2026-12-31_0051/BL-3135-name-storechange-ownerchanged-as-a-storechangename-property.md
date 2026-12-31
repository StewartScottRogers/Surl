---
id: BL-3135
title: Name StoreChange.OwnerChanged as a StoreChangeName property
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3111]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangeName.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreChangeNameTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3135 — Name StoreChange.OwnerChanged as a StoreChangeName property

## Goal

`StoreChangeName` has an `OwnerChanged` static property, as it has one for every other `StoreChange` member.

## Context

BL-3111 added `StoreChange.OwnerChanged` (ADR-0241 decision 2) and could touch only `StoreChange.cs` in the library; `StoreChangeName.WellKnown` already lists it.

## Acceptance criteria

- [x] `StoreChangeName.OwnerChanged` exists, is documented, and `StoreChangeNameTests.StaticProperties_EachIsItsMember` asserts it.

## Notes

Added the property and asserted it in `StaticProperties_EachIsItsMember`, replacing the text spot check that stood in for it (the text is covered by `Conversion_EveryStoreChange_IsItsSnakeCaseName_AndRoundTrips`). Build and fast tests green.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. StoreChangeName.OwnerChanged exists, documented and asserted
