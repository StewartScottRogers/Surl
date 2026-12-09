---
id: BL-2473
title: Load the service state by walking the store registry in dependency order
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2470, BL-2472]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-058
created: 2026-12-09
completed:
---
# BL-2473 — Load the service state by walking the store registry in dependency order

## Goal

At start the composition registers the built-in stores in the store registry and loads them by walking it in
BL-2468's derived order. The hand-written sequence in `LoadServiceStateAsync` is gone, and the first malformed file
reported is the same as today.

## Context

ADR-0200 decisions 3 and 4. `SurlServerComposition.LoadServiceStateAsync`
(`Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`) calls the loaders one after another: bus,
mail, LDAP directory, object metadata index, DNS zones. `ComposeUnderTheLockAsync`
(`SurlServerComposition.Start.cs`) calls it under the data-directory lock and builds `ServiceState`. Replace the
sequence with: register each built-in store (BL-2471's registry), derive the order (BL-2468), and call each store's
`LoadAsync` (BL-2472) in that order. Stop at the first failure with today's `CouldNotReadFile` (37) message.
`ServiceState` keeps its typed properties here, filled from the registry. BL-2474 removes them.

Loading still happens after the lock and before any listener binds (ADR-0100). Without `--directory` each store
starts in memory, as today.

## Acceptance criteria

- [ ] `LoadServiceStateAsync`, or its replacement as ADR-0200 names it, contains no per-store call sequence: it walks the registry's derived order.
- [ ] A test with malformed files for both the bus and the mail store shows the bus's failure reported, as today. A test with malformed mail and LDAP files shows the mail failure reported.
- [ ] The existing start and loader tests in `Surl.Composition.UnitTests` (`SurlServerCompositionTests` and the data-directory tests) pass with expected messages and exit codes unchanged.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a custom store registered later (BL-2475) loads in its derived place with no edit here.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): load order over all registered stores is bus, mail, accounts, proxy accounts, TLS-SRP accounts, keyspace, directory, content, producers, sessions, zones, exchanges, uploads; the AMQP exchanges store exists only after the servers are composed, so a second walk of the same order loads it; a registered store that is not held still loads.
