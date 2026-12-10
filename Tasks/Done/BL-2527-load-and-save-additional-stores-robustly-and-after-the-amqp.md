---
id: BL-2527
title: Load and save additional stores robustly and after the AMQP exchanges they depend on
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2527 — Load and save additional stores robustly and after the AMQP exchanges they depend on

## Goal

A host's or test's own store that fails to load ends the start with (37) like a built-in, a failure to save one store
never stops the others or replaces the serve outcome, the save at serve end runs even when serving fails, and a store
that depends on `exchanges` loads after them.

## Context

From the 2026-12-09 correctness review:
- `StoreLoadWalk.RunAsync` (~lines 466-473) catches only `StoreLoadException` and `ServiceStateLoadException`; a custom
  store whose `IStoreFolder.OpenReadAsync` throws `IOException` ends the start with that raw exception instead of (37).
- `ComposedStores.SaveAsync` (~line 256) lets any exception other than `IOException`/`UnauthorizedAccessException`
  skip the remaining saves and replace the serve outcome.
- `ComposedServing.ServeAsync` (~lines 143-148) saves only after `ServeUntilStoppedAsync` returns normally; if it throws
  (`acceptFailure`/`stopFailure`) a test's own store loses its data.
- A store depending on `exchanges` loads before them: the first walk skips the dependency as optional, because
  `RegisterAmqp0Exchanges` runs after `AddAdditionalStoresAsync`.

## Acceptance criteria

- [x] An `IOException` or `UnauthorizedAccessException` from a custom store's load is `(37) Could not read <file>: <reason>`
      (or the store's folder when no file is known), with a test.
- [x] A save that throws any exception writes the existing warning line and the other stores still save; the serve
      outcome is unchanged; tests cover a non-I/O exception.
- [x] The save at serve end runs when serving ends by failure too, with a test.
- [x] A custom store depending on `exchanges`, with an AMQP 0-9-1 server composed, loads after the exchanges; a test pins it.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-09: Created by the coordinator from the correctness review (considered findings 3, 4, 5).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Composition measured 100/100, 0 failing members; 83 test projects passed.
- 2026-12-09: Doing -> Done. A host store's load file errors are (37), saves never stop the others and run when serving fails, and exchange-dependent stores load after the exchanges
