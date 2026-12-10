---
id: BL-2516
title: Let an additional store depend on every built-in store the instance holds
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2484]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2516 — Let an additional store depend on every built-in store the instance holds

## Goal

A host's or test's own store (BL-2475, BL-2476) may declare a dependency on any built-in store the instance holds,
`accounts` included, and the start accepts it.

## Context

- ADR-0200: a store's `Dependencies` name other registered stores; an unknown name refuses the start with exit 2.
- BL-2494 (add4d4eaa) found that a `calendar` store depending on `accounts` is refused with "depends on 'accounts',
  which no store registers": the start's `StoreRegistry` checks additional stores' dependencies against the
  stores registered for loading (BL-2473), and the accounts store is not among them. The recipe test was switched to
  depend on `mail` to work around it.
- Start in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs` (where `AdditionalStores` are
  registered) and `StoreRegistry`. BL-2515 handles dependencies on optional built-in stores that are not held.

## Acceptance criteria

- [x] An additional store depending on `accounts` starts, and resets after the accounts in the derived order.
- [x] An additional store depending on each other always-held built-in store (`content`, `mail`, `bus`) starts.
- [x] A dependency on a name no store registers is still refused with exit 2 and the same text.
- [x] `StandInCustomStoreRecipeTests` in `Application/Surl.Api.UnitTests` declares `calendar`'s dependency on `accounts`,
      as the stand-in recipe intends, and passes.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a test's calendar store follows the accounts it is kept per, so a reset never leaves it naming a removed account.

## Log

- 2026-12-09: Created by the coordinator from BL-2494's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered: the start registers an accounts entry in the load registry so additional stores may depend on it; the recipe test now depends on accounts. Coverage measured: 0 failing members.
- 2026-12-09: Doing -> Done. An additional store may depend on accounts and every always-held built-in
