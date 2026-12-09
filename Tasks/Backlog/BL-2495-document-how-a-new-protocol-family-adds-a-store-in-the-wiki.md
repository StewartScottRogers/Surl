---
id: BL-2495
title: Document how a new protocol family adds a store in the wiki, glossary, FR-061 and project guides
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2484, BL-2489, BL-2493, BL-2494]
touches: [Documentation/Wiki, Documentation/Product/Requirements.md, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Api/README.md]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2495 — Document how a new protocol family adds a store in the wiki, glossary, FR-061 and project guides

## Goal

The documents state, true of the code as merged, how a store is added, named, ordered, persisted, controlled and
observed, and that the stores are an open extension point.

## Context

ADR-0200 and the tasks that built it (BL-2461 to BL-2494). Read the merged code and tests, not the task bodies, for
the exact names.

## Acceptance criteria

- [ ] `Documentation/Wiki/Surl-As-A-Stand-In.md` has an "Adding a store" section. It walks through `ISurlStore`, declared dependencies, `options.Stores.Add`, `GetStore<T>()`, operations as data, the generic control routes and `surl-mcp` tools, and the seed option, linking `StandInCustomStoreRecipeTests`.
- [ ] `Documentation/Wiki/Glossary.md` defines store name, store-change name, store registry, store operation and declared store dependency, each in one place.
- [ ] `Documentation/Product/Requirements.md` FR-061 states the open store extension point and the generic seed, read and list surface, ending with the built-by task IDs and tests, as its existing text does. FR-060 names the store-change filter.
- [ ] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says a new store is one registration class plus one registry entry, with no other edit, and drops any sentence about `ComposedStores`' per-store constructor parameters.
- [ ] `Application/Surl.Api/README.md` shows `options.Stores.Add` beside `options.ProtocolServers.Add` in a short example.
- [ ] No document still states that `StoreKind` is the only set of stores or that stores cannot be added. Check `grep -rn "Stores are not replaceable\|StoreKind" Documentation Application/*/CLAUDE.md Application/*/README.md`, and keep only the true statements.

## Notes

- No upstream curl measurement applies.
- Stand-in: the wiki is where another team learns to plug its protocol family in.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 (BL-2460): also state in the wiki that `StoreKind` and `StoreChange` stay frozen at 13 and 19 members, that `Surl.Api` keeps its `StoreKind` members beside the `StoreName` ones, and the `change` filters of BL-2496 and BL-2497.
