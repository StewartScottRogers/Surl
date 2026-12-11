# Surl.Composition.Stores.UnitLibrary

The shared stores' composition root: the store extension point and every shared store's composition, save, load, snapshot and restore (ADR-0206 decision 2). A composition root (ADR-0206 decision 4): no protocol server may reference it, and it references no host and neither Surl.Cli nor Surl.Composition.

Scaffolded empty by BL-2552 (ADR-0206, Project-Split-Plan task C1); the moves that fill it are
named in ADR-0206. It is held to the same quality gates as every library.

Holds since BL-2553 (C2), namespace `Surl.Composition.Stores`: `StoreRegistry`, `StoreDescription`, `StoreRegistrationException`,
`StoreOrdering`, `BuiltInStoreOrder`, `StoreFolderNames`, `SameNameStores`, `StoreLoadWalk`, `DelegateStoreAdapter`,
`AdditionalStore`, `LoadedServiceStore`, `ServiceState`, `ServiceStateLoadException`, `TakenSnapshot` and
`ContentFileSystemStoreFolder`. `AdditionalStore`'s factory takes `IAdditionalStoreServices`, which `Surl.Composition`'s
`ComposedProtocolServices` implements, so this library never names `ComposedProtocolServices`. `InternalsVisibleTo` is for
`Surl.Composition.Stores.UnitTests` and `Surl.Composition.UnitTests` only.

Holds since BL-2554 (C3), same namespace: the 22 `*StoreRegistration` classes, `CoreStoreRegistrations`, `DnsZoneFolderStore`,
`MailOwnerAgreement`, `IdentifierRandomNumberGenerator`, `AccountBookStoreOperations`, `AccountOperationArguments`, the `Composed*` page
and result types with `ComposedStoreException` (the registrations return them, so they moved ahead of C4), `StoreReadLimit` (the
16 MiB read limit that `ComposedStores.MaxReadBytes` re-exports) and `MailStoreSettings` (what `MailStoreRegistration.LoadAsync` takes
instead of the parsed command line; `SurlServerComposition` reads the command line, so this library never names `Surl.Cli`).
Registration types that `ComposedStores` and the server start still call from `Surl.Composition` are `public` with XML docs until C4
and C5 move those callers.
Holds since BL-2555 (C4), same namespace: `ComposedStores` and its 12 partials (a partial class cannot span assemblies, so `.Save` came
with it), `ComposedSnapshot` (the facade returns it), and `AccountGroupExpansion` with its `AccountGroupDefinition` and
`AccountGroupMember` input types. `AccountGroupExpansion` names no command-line type: `Surl.Composition`'s `CommandLineAccountGroups`
maps `ConfiguredGroup` and `ConfiguredMember` to them (ADR-0206 decision 8). `AccountStoreRegistration` and
`ProxyAccountStoreRegistration` are internal again; the other registrations stay `public` until the server start moves (C5/C6).
Holds since BL-2556 (C5), same namespace: StoresSavedWhenDisposed (saves the stores when a serving is disposed; public because ComposedServing calls it) and the data directory lock, DataDirectoryProbe, DataDirectoryLock and DataDirectoryLockOutcome (public: surl, Surl.Api and the start take them as seams).
