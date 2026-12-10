---
id: BL-2473
title: Load the service state by walking the store registry in dependency order
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2468, BL-2471, BL-2506, BL-2507, BL-2508, BL-2509, BL-2510]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Console.UnitTests/CommandLineRunnerLdapTests.cs, Application/Surl.Console.UnitTests/CommandLineRunnerSmtpTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2473 — Load the service state by walking the store registry in dependency order

## Goal

At start the composition registers the built-in stores in the store registry and loads them by walking it in
BL-2468's derived order. The hand-written sequence in `LoadServiceStateAsync` is gone, the first malformed file
reported is the same as today, and `ComposedProtocolServices.GetStore<T>()` finds a store in that registry.

## Context

ADR-0200 decisions 3 and 4. `SurlServerComposition.LoadServiceStateAsync`
(`Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`) calls the loaders one after another: bus,
mail, LDAP directory, object metadata index, DNS zones. `ComposeUnderTheLockAsync`
(`SurlServerComposition.Start.cs`) calls it under the data-directory lock and builds `ServiceState`. Replace the
sequence with: register each built-in store (BL-2471's registry), derive the order (BL-2468), and call each store's
`LoadAsync` (BL-2506 to BL-2510, which split BL-2472) in that order. Stop at the first failure with today's
`CouldNotReadFile` (37) message, and keep the mail store's route refusal at exit 2 (BL-2507). The AMQP 0-9-1
exchanges load in a second walk after the servers are composed (ADR-0200 decision 3). `ServiceState` keeps its
typed properties here, filled from the registry. BL-2474 removes them.

Add `ComposedProtocolServices.GetStore<T>()` (`ComposedProtocolServices.cs`), forwarding to the start's registry;
this moved here from BL-2471, which now adds the registry class alone. The tests in `touches` call the public
`Load*Async` loaders directly (in `Surl.Composition.UnitTests` and the two `Surl.Console.UnitTests` files); where a
loader goes, rewrite its test against the walk or the store's `LoadAsync` with the same expected text.

Loading still happens after the lock and before any listener binds (ADR-0100). Without `--directory` each store
starts in memory, as today.

## Acceptance criteria

- [x] `LoadServiceStateAsync`, or its replacement as ADR-0200 names it, contains no per-store call sequence: it walks the registry's derived order.
- [x] A test with malformed files for both the bus and the mail store shows the bus's failure reported, as today. A test with malformed mail and LDAP files shows the mail failure reported.
- [x] The existing start and loader tests in `Surl.Composition.UnitTests` (`SurlServerCompositionTests` and the data-directory tests) and `Surl.Console.UnitTests` pass with expected messages and exit codes unchanged.
- [x] A test shows `ComposedProtocolServices.GetStore<T>()` of a started composition returns the same instance as the typed property it will replace, for the mail store and the message bus.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a custom store registered later (BL-2475) loads in its derived place with no edit here.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): load order over all registered stores is bus, mail, accounts, proxy accounts, TLS-SRP accounts, keyspace, directory, content, producers, sessions, zones, exchanges, uploads; the AMQP exchanges store exists only after the servers are composed, so a second walk of the same order loads it; a registered store that is not held still loads.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on the five load tasks BL-2506 to BL-2510 (BL-2472's split), BL-2468 (`StoreOrdering`) and BL-2471 (`StoreRegistry`) instead of BL-2470 and BL-2472; the mail agreement is not needed to load. Gains `ComposedProtocolServices.GetStore<T>()` and its criterion from BL-2471. Giving `Amqp0ExchangeStoreRegistration` a `LoadAsync` over `LoadAmqp0ExchangesAsync`'s files, for the second walk, is this task's (no other task has it). Touches stay the two Composition projects, since this restructures the start and many loader tests, plus the two `Surl.Console.UnitTests` files that call the loaders directly (they were under-declared). It runs alone in Composition, as it did.
- 2026-12-09: Coordinator note from BL-2468: StoreOrdering.DeriveResetOrder checks only Dependencies, so an unknown LoadsAfter name is refused only by DeriveLoadOrder. ADR-0200 says LoadsAfter is checked the same way, so call DeriveLoadOrder at start so a bad LoadsAfter refuses the start.
- 2026-12-09: Coordinator note from BL-2471: StoreRegistry.Add refuses every built-in name, as ADR-0200 requires for hosts. Registering the built-in stores into the same registry needs a separate internal path that skips that check, with the public Add still refusing them.
- 2026-12-09: Coordinator note from BL-2507 (47f1bc768): the static `MailStoreRegistration.LoadAsync` copies `.surl/mail` into an in-memory file system before `MailboxStore.LoadAsync`, so mail saved after a load through it never reaches disk. When the start switches to this path, the mail store must still save to the `--directory` files (write back, or load over the disk file system). Add a test that a message delivered after start is on disk. A refused route propagates as `MailRouteException` (exit 2), apart from `StoreLoadException` (exit 37).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. The start loads the service state by walking the store registry in derived order; GetStore<T> reads the same registry
