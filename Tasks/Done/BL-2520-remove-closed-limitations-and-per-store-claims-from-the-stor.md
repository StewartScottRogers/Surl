---
id: BL-2520
title: Remove closed limitations and per-store claims from the store docs
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Product/Requirements.md, Documentation/Wiki/Surl-As-A-Stand-In.md, Application/Surl.Api/README.md, Application/Surl.Api/CLAUDE.md, Application/Surl.Api/SurlSnapshot.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitLibrary/ComposedStores.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2520 — Remove closed limitations and per-store claims from the store docs

## Goal

Every document and doc comment about stores states only what the code does now: no limitation that BL-2512, BL-2514,
BL-2515, BL-2516 or BL-2518 removed, and no false claim about `ComposedStores`' members or chosen-set support.

## Context

Findings from the 2026-12-09 alignment audit (numbers are the audit's):
1. `Documentation/Product/Requirements.md:98` (FR-061) "Open:" lists five limitations that are closed; "Built by" misses BL-2512, 2514, 2515, 2516, 2518.
2. `Documentation/Wiki/Surl-As-A-Stand-In.md:296-300` "Limits today" says a dependency on `accounts` is refused (BL-2516 closed it); the absent-optional-built-in note is now a feature. Wiki prose should not name task IDs.
3. `Application/Surl.Api/README.md:574` and 4. `Application/Surl.Composition.UnitLibrary/CLAUDE.md:284` say `accounts` is refused "until BL-2516".
5. Composition `CLAUDE.md:187` says `StoreKind` overloads forward until BL-2466 deletes them; none remain on `ComposedStores`. `ComposedStores.cs:99-155` XML docs cref `StoreKind.*` where they mean store names.
6. Composition `CLAUDE.md:214-216` and `ComposedStores.cs:17-20` say surl-mcp and the control endpoint do not take a chosen set of stores; both do (BL-2293, BL-2287).
7. Composition `CLAUDE.md:264-269` says `ComposedStores` has no per-store parameter, property or file; the `ComposedStores.<Store>.cs` partials hold typed facades (`SeedMailAsync`, `ReadKey` ...).
15. Composition `CLAUDE.md:217-419`, `Surl.Api/CLAUDE.md:77` and `SurlSnapshot.cs:49` say stores "join `StoreKind.X` to the order" and order "after the broker stores"; registrations are keyed by `StoreName` and `BuiltInStoreOrder` declares the order.

## Acceptance criteria

- [x] Each of findings 1-7 and 15 above is fixed at the place named, checked against the code it describes.
- [x] No document under `Documentation/` or any `CLAUDE.md`/`README.md` in `Application/` names BL-2512, 2514, 2515, 2516 or 2518 as still open.
- [x] The Composition `CLAUDE.md` describes the `ComposedStores.<Store>.cs` partials as typed facades over the registrations, and says a new store needs none.
- [x] `dotnet build -warnaserror` is clean (XML doc crefs compile).

## Notes

- Docs and doc comments only; no behaviour changes.

## Log

- 2026-12-09: Created by the coordinator from the align-and-document audit of the store refactor.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Findings 1-7 and 15 verified against code and fixed. Finding 15 at Surl.Api/CLAUDE.md:77 was already correct (it says StoreNames lists every store, Stores only built-in); SurlSnapshot.cs summary and Stores doc fixed instead. Added to Composition CLAUDE.md the per-store registration lines naming StoreName. Build clean.
- 2026-12-09: Doing -> Done. Store docs and doc comments state only what the code does: closed limitations (BL-2512, 2514, 2515, 2516, 2518) and per-store claims removed
