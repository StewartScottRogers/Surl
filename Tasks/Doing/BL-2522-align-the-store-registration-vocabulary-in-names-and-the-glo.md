---
id: BL-2522
title: Align the store registration vocabulary in names and the glossary
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2520]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Console.UnitTests, Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-09
completed:
---
# BL-2522 — Align the store registration vocabulary in names and the glossary

## Goal

One concept has one name across the store code and the glossary, and each store type's name says what it is.

## Context

Findings from the 2026-12-09 alignment audit:
- 11. `ComposedStoreRegistration` (class doc and crefs) calls itself "one store's entry in a registration list" and says
  the built-ins are registered through it; it is only the delegate adapter for the small stores (exchanges, producers,
  sessions, uploads ...). Its `Dependencies` default (`BuiltInStoreOrder.Before(store)`) is undocumented.
- 12. One thing, an `ISurlStore`, is called a "control" (`controls`, `RegisteredStores` in `ComposedStores.cs:66-83`),
  a "registration" and an "entry" (`LoadedServiceStore`'s "controlling entry"). "Additional store", "custom store",
  "a test's own store" also mean one thing. The glossary lacks `ISurlStore`/store, store agreement, store folder and
  additional store.
- 13. `SameKindStoreRegistrations` and its `kind` parameter look stores up by `StoreName`; Composition `CLAUDE.md:419`
  says "finds a store's control by kind".
- 14. `ServiceState`/`LoadServiceStateAsync` now hold and walk a `StoreRegistry` of the loaded stores plus the
  `ObjectMetadataIndex`; Composition `CLAUDE.md:151` and `:159-162` contradict each other on how the AMQP 0-9-1
  exchanges load.

## Acceptance criteria

- [ ] `ComposedStoreRegistration` is renamed to a name that says it adapts delegates to `ISurlStore` (for example
      `DelegateStoreAdapter`), its summary says which stores use it, and its `Dependencies` default is documented.
- [ ] `SameKindStoreRegistrations` and its parameter are renamed for lookup by name.
- [ ] `ComposedStores`' `controls` field and related wording use one term chosen with the glossary.
- [ ] `ServiceState`/`LoadServiceStateAsync` are renamed if their names no longer say what they hold, or their docs say it.
- [ ] `Documentation/Wiki/Glossary.md` has rows for store (`ISurlStore`), store agreement, store folder and additional
      store, and names one term for a store added by a host or test.
- [ ] The Composition `CLAUDE.md` matches the new names and says once how the AMQP 0-9-1 exchanges load.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- Renames are internal or not part of a supported interface (`Surl.Composition` types are public but not supported);
  `Surl.Api`'s public `SurlStoreRegistration` is out of scope.

## Log

- 2026-12-09: Created by the coordinator from the align-and-document audit of the store refactor.
- 2026-12-09: Backlog -> Doing.
