---
id: BL-2471
title: Add the store registry with its typed GetStore<T> lookup
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2467, BL-2468]
touches: [Application/Surl.Composition.UnitLibrary/StoreRegistry.cs, Application/Surl.Composition.UnitTests/StoreRegistryTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2471 — Add the store registry with its typed GetStore<T> lookup

## Goal

`Surl.Composition` has an explicit, AOT-safe store registry: stores are added by name, a duplicate name is refused,
and a typed `GetStore<T>()` and a by-name lookup find a registered store. Exposing it on `ComposedProtocolServices`
is BL-2473's.

## Context

ADR-0200 decision 4 gives the type name, members and refusals. The registry is a plain ordered list with explicit
`Add` calls. No reflection, attribute or assembly scanning (root `CLAUDE.md`, native AOT; ADR-0124 decision 2).
`GetStore<T>()` returns the one registered store that is a `T`. It refuses none or several with the exception
ADR-0200 names, and finds it with an `is T` test, not `Type` reflection.

Add `Application/Surl.Composition.UnitLibrary/StoreRegistry.cs` alone, tested with test-only `ISurlStore`s. The
refusal type is `StoreRegistrationException`, which BL-2468 adds. Registering the built-in stores into a registry at
start, `ComposedProtocolServices.GetStore<T>()` over it, and loading through it, are BL-2473's work. The typed
properties stay until BL-2474.

## Acceptance criteria

- [x] Registry tests show adding stores in order with `isHeld`, a duplicate name, a `default` name and a built-in name each refused with ADR-0200's `StoreRegistrationException` text, `GetStore<T>()` finding the one store whose `Instance` is a `T` (a custom store's `Instance` is itself), refusing none (`No registered store is of the requested type.`) and refusing two (`More than one registered store is of the requested type: <names>.`), and the by-name lookup finding and missing.
- [x] The registry's source file contains no `GetType()`, `typeof(...)` member lookup or `Activator` call.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, including the AOT analyzers.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Embeddable": one registry per instance, never static, so many instances run side by side.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 4 (BL-2460): `StoreRegistry` is public with `Add(ISurlStore, bool isHeld = true)`, `Stores`, `Find(StoreName)`, `IsHeld(StoreName)` and `GetStore<T>() where T : class`, which matches a store's `Instance` (default `this`; a built-in registration returns its domain object such as `MailboxStore` or `MessageBus`) with an `is T` test, and its refusal texts use no `typeof`.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): the registry alone, in two new files, depending on BL-2467 (`ISurlStore`) and BL-2468 (`StoreRegistrationException`) instead of BL-2469, so it runs early beside other work. The criterion "`ComposedProtocolServices.GetStore<T>()` of a started composition returns the same instance as the typed property it will replace, for the mail store and the message bus" moved to BL-2473, which builds the start's registry; it needs the built-in registrations as `ISurlStore`s, which this task no longer waits for. Leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. StoreRegistry with typed GetStore<T> lookup, explicit and AOT-safe
