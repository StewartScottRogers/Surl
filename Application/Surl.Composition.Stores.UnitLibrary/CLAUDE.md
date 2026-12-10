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
