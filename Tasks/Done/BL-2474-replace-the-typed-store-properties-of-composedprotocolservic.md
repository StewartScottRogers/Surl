---
id: BL-2474
title: Replace the typed store properties of ComposedProtocolServices and ServiceState with GetStore<T>
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2473]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api/SurlProtocolServices.cs, Application/Surl.Console.UnitTests/CommandLineRunnerLdapTests.cs, Application/Surl.Console.UnitTests/CommandLineRunnerSmtpTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2474 — Replace the typed store properties of ComposedProtocolServices and ServiceState with GetStore<T>

## Goal

The protocol server registrations reach every shared store through `ComposedProtocolServices.GetStore<T>()`, and
`ComposedProtocolServices` and `ServiceState` have no per-store property, as ADR-0200 decision 4 lists them.

## Context

ADR-0200 decision 4. Typed properties today: `ComposedProtocolServices.ContentStore`, `MailStore`, `MessageBus`,
`LdapServer`, `ObjectMetadataIndex`, `DnsZones` and `RedisKeyspace`
(`Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs`), and `ServiceState`'s `MessageBus`,
`MailStore`, `LdapServer`, `ObjectMetadataIndex` and `DnsZones` (`ServiceState.cs`). Their readers are the `Create`
lambdas of `ProtocolServerRegistrations.Original`, `ExtendedProtocolServers.Registrations`,
`ExtendedProtocolServerServices`, `ComposeStores` in `SurlServerComposition.Start.cs`, and the composition files
that build the stores. ADR-0200 says which non-store services (for example `Mqtt5BrokerState`, `CoapObservations`)
stay typed. Store-like objects become registry entries only where it says so.

`Application/Surl.Api/SurlProtocolServices.cs` reads `services.ContentStore`, `MailStore` and `MessageBus`. Change
those three lines to `GetStore<T>()` so the solution builds. The `Surl.Api` public properties stay (typed facades
are kept), and BL-2476 adds `GetStore<T>()` there.

## Acceptance criteria

- [x] `ComposedProtocolServices` and `ServiceState` have none of the store properties listed above, or only those ADR-0200 keeps, each documented as forwarding to the registry.
- [x] `grep -n "services\.\(ContentStore\|MailStore\|MessageBus\|LdapServer\|DnsZones\|RedisKeyspace\|ObjectMetadataIndex\)" Application/Surl.Composition.UnitLibrary/*.cs` finds no reader outside what ADR-0200 keeps.
- [x] Every existing `Surl.Composition.UnitTests` and `Surl.Api.UnitTests` test passes, cross-protocol ones included (`SurlServerCompositionTests.SharedStores.cs`).
- [x] `dotnet build -warnaserror` is clean for the whole solution.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Composition.UnitLibrary` and `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: same objects, reached another way.
- Stand-in: "Composable": same-job protocols still share one store instance, found by type.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 4 (BL-2460): `ObjectMetadataIndex`, `Mqtt5BrokerState`, `CoapObservations` and every non-store service stay typed (the index is loaded through the content registration); the six store properties become `GetStore<T>()`.
- 2026-12-09: Reviewed for parallelism (coordinator request 2026-12-09): kept whole-project Composition touches, because removing `ServiceState`'s and `ComposedProtocolServices`' properties reaches every composition file and the tests that build a `ServiceState` (`CoapsCompositionTests`, `DnsOverQuicCompositionTests`, `ExtendedProtocolServersTests`, `SchemeAuthenticationPoliciesTests` and more); added the two `Surl.Console.UnitTests` files that use the loaders' results, which were under-declared. `ComposedProtocolServices.GetStore<T>()` now comes from BL-2473. No task waits on this one but BL-2495, so it runs whenever the Composition project is free.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Done. ServiceState is now (StoreRegistry Stores, ObjectMetadataIndex) with ServiceState.Of for already-made stores; ComposedProtocolServices registers the served ContentStore in that registry and RegisterKeyspace() registers the keyspace; all readers use GetStore<T>(). Measure-CodeQuality.ps1 run per library: Surl.Composition.UnitLibrary and Surl.Api each 0 failing members.
- 2026-12-09: Doing -> Done. ComposedProtocolServices and ServiceState reach every store through GetStore<T>
