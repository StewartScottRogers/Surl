---
id: BL-3190
title: Name StoreChange.LinkCreated as a StoreChangeName property
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3112]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangeName.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreChangeNameTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3190 — Name StoreChange.LinkCreated as a StoreChangeName property

## Goal

`StoreChangeName` has a `LinkCreated` static property, as it has one for the other `StoreChange` members.

## Context

BL-3112 added `StoreChange.LinkCreated` (ADR-0242 decision 9) and could not touch `StoreChangeName.cs`; `StoreChangeName.WellKnown` already lists it. See BL-3135, the same for `OwnerChanged`.

## Acceptance criteria

- [x] `StoreChangeName.LinkCreated` exists, is documented, and `StoreChangeNameTests.StaticProperties_EachIsItsMember` asserts it.

## Notes

The property is a one-line expression body, covered by `StaticProperties_EachIsItsMember`.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. StoreChangeName.LinkCreated exists, documented and asserted by StaticProperties_EachIsItsMember
