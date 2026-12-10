---
id: BL-2495
title: Document how a new protocol family adds a store in the wiki, glossary, FR-061 and project guides
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2474, BL-2484, BL-2489, BL-2493, BL-2494]
touches: [Documentation/Wiki, Documentation/Product/Requirements.md, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Api/README.md, Application/Surl.Api/CLAUDE.md, Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2495 — Document how a new protocol family adds a store in the wiki, glossary, FR-061 and project guides

## Goal

The documents state, true of the code as merged, how a store is added, named, ordered, persisted, controlled and
observed, and that the stores are an open extension point.

## Context

ADR-0200 and the tasks that built it (BL-2461 to BL-2494). Read the merged code and tests, not the task bodies, for
the exact names.

## Acceptance criteria

- [x] `Documentation/Wiki/Surl-As-A-Stand-In.md` has an "Adding a store" section. It walks through `ISurlStore`, declared dependencies, `options.Stores.Add`, `GetStore<T>()`, operations as data, the generic control routes and `surl-mcp` tools, and the seed option, linking `StandInCustomStoreRecipeTests`.
- [x] `Documentation/Wiki/Glossary.md` defines store name, store-change name, store registry, store operation and declared store dependency, each in one place.
- [x] `Documentation/Product/Requirements.md` FR-061 states the open store extension point and the generic seed, read and list surface, ending with the built-by task IDs and tests, as its existing text does. FR-060 names the store-change filter.
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says a new store is one registration class plus one registry entry, with no other edit, names each built-in store's registration class, `StoreOrdering`, `StoreRegistry` and `ContentFileSystemStoreFolder`, and drops any sentence about `ComposedStores`' per-store constructor parameters; `Application/Surl.Api/CLAUDE.md` names `SurlServerOptions.Stores`, `DescribeStores`, `RunStoreOperationAsync` and `SurlEventQuery.Change`.
- [x] `Application/Surl.Api/README.md` shows `options.Stores.Add` beside `options.ProtocolServers.Add` in a short example.
- [x] No document still states that `StoreKind` is the only set of stores or that stores cannot be added. Check `grep -rn "Stores are not replaceable\|StoreKind" Documentation Application/*/CLAUDE.md Application/*/README.md Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md`, and keep only the true statements.

## Notes

- No upstream curl measurement applies.
- Stand-in: the wiki is where another team learns to plug its protocol family in.
- Written from the merged code: where it is still open the documents say so and name the task (BL-2512 loaders, BL-2514 typed
  refusal, BL-2515 built-in order, BL-2516 dependency on `accounts`). Also stated as limitations without a task: nothing calls
  `SaveAsync`, and `surl-mcp`'s `store` filter and `stores` array are schema enums of the 13 built-in names. Fixed on the way:
  a stray `$nl` in `Application/Surl.Api/CLAUDE.md`, the stale `ComposedStores.StoreOrder` and constructor sentences, and
  "the command line takes no start-time seeds" now that `--seed` exists. The remaining `StoreKind` mentions are true of the 13
  built-in stores.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 (BL-2460): also state in the wiki that `StoreKind` and `StoreChange` stay frozen at 13 and 19 members, that `Surl.Api` keeps its `StoreKind` members beside the `StoreName` ones, and the `change` filters of BL-2496 and BL-2497.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): the narrowed Composition and `Surl.Api` tasks were told to leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` and `Application/Surl.Api/CLAUDE.md` to this task so they do not collide on them, so criterion 4 now covers both guides and the classes BL-2468, BL-2471, BL-2479 to BL-2481, BL-2500 and BL-2501 to BL-2505 add; `Application/Surl.Api/CLAUDE.md` and the `Surl.Protocol.Abstractions` guide (its `StoreChangedEvent` sentence names `StoreKind`) join touches and criterion 6's check. Depends on BL-2474 as well, which no other dependency reached and whose `ServiceState` change the guide describes. Context's "BL-2461 to BL-2494" now also takes in BL-2496 to BL-2510.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. the wiki, glossary, FR-060, FR-061 and project guides say how a protocol family adds a store
