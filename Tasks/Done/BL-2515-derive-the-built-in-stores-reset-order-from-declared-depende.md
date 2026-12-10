---
id: BL-2515
title: Derive the built-in stores' reset order from declared dependencies
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2484]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2515 — Derive the built-in stores' reset order from declared dependencies

## Goal

The order `ComposedStores` resets, snapshots and restores in comes from each store's declared `Dependencies`
alone, so registering the built-in stores in another sequence gives the same order, and an additional store that
depends on a store the start does not hold is handled.

## Context

- ADR-0200: the order is derived from what each store declares, never from a list.
- BL-2484 (0cc48fec0) builds `ComposedStores` from the `StoreRegistry` through `StoreOrdering.DeriveResetOrder`, but
  the built-in registrations declare no `Dependencies`. Today's order (content, mail, bus, accounts, proxy
  accounts, TLS-SRP accounts, keyspace, directory, brokers, zones, uploads, then additional stores) still comes
  from the sequence `ComposeStores` registers them in. BL-2484 ticked its "derived order" criterion with a note.
- Optional stores (proxy accounts, TLS-SRP accounts, keyspace, directory, zones, exchanges, uploads) exist only
  when composed or served, so a declared dependency on one must not refuse the start when it is absent.
- BL-2484 also left one edge: an additional store (BL-2475) that depends on the AMQP 0-9-1 exchanges while no
  AMQP server is composed fails at the registry's final build.

## Acceptance criteria

- [x] Each built-in registration declares the `Dependencies` (or ordering declaration ADR-0200 allows) that produce
      today's order, and a test that registers them in reverse gets the same reset, snapshot and restore order.
- [x] A dependency on an optional built-in store that is not held is satisfied (or skipped) without refusing the start.
- [x] An additional store depending on `exchanges` with no AMQP 0-9-1 server composed either starts or is refused with
      exit 2 and ADR-0200's text before anything binds; a test pins which.
- [x] Every existing order test passes unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a test suite's own store slots into the order by what it declares, whichever protocols the instance serves.

## Log

- 2026-12-09: Created by the coordinator from BL-2484's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. BuiltInStoreOrder declares each built-in's Dependencies (full prefix); StoreOrdering skips an absent optional built-in; additional store depending on exchanges with no AMQP server starts (ADR-0200 amendment 2026-12-09). Measure-CodeQuality -Library Surl.Composition.UnitLibrary: 0 failing members.
- 2026-12-09: Doing -> Done. Built-in stores reset order derives from declared Dependencies; absent optional built-ins are skipped
