---
id: BL-2468
title: Derive the store order from the dependencies each store declares
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2462, BL-2467]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2468 — Derive the store order from the dependencies each store declares

## Goal

`Surl.Composition` has a store-order function that turns registered stores and their declared dependencies into
the order to load, reset and snapshot them, refusing a cycle or an unknown dependency.

## Context

ADR-0200 decision 3. Add the function as a new internal type in `Application/Surl.Composition.UnitLibrary`, named
per the ADR. It does a stable topological sort, and among stores whose dependencies are met the earlier-registered
one comes first. It does not yet replace any hard-coded order: BL-2473 uses it for loading and BL-2484 for reset
and snapshot. This task only proves the function, including that ADR-0200's built-in declarations reproduce both of
today's orders:

- reset and snapshot: content, mail, bus, accounts, proxy_accounts, tls_srp_accounts, keyspace, directory,
  exchanges, producers, sessions, zones, uploads (ADR-0124 amendment of 2026-11-27);
- load: bus, mail, directory, the object metadata index, zones, then exchanges, as
  `SurlServerComposition.LoadServiceStateAsync` and `ComposeUnderTheLockAsync` run it (ADR-0200 records this
  against ADR-0100's text).

## Acceptance criteria

- [ ] Tests show a chain and a diamond of dependencies ordered dependencies-first, and independent stores kept in registration order.
- [ ] A test shows a cycle refused with the exception and message ADR-0200 names, the message listing the stores in the cycle.
- [ ] A test shows a dependency on a name no store registers refused with the exception and message ADR-0200 names.
- [ ] Two tests feed ADR-0200's built-in declarations (its table) in registration order and assert the derived reset order (content, mail, bus, accounts, proxy_accounts, tls_srp_accounts, keyspace, directory, exchanges, producers, sessions, zones, uploads) and the derived load order (bus, mail, accounts, proxy_accounts, tls_srp_accounts, keyspace, directory, content, producers, sessions, zones, exchanges, uploads), the latter showing the six file-reading stores in today's relative order bus, mail, directory, content, zones, exchanges.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Deterministic": a custom store's place in reset and load is derived, never edited into a list.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): the sort is the internal static class `StoreOrdering` (reset, snapshot and restore use `Dependencies`, load uses `Dependencies` and `LoadsAfter`); a cycle is `InvalidOperationException` `The stores depend on each other in a cycle: calendar, notes.` (stores in registration order) and an unknown dependency `The store 'calendar' depends on 'nope', which no store registers.`; the built-ins declare no `Dependencies`, so the reset order is registration order.
