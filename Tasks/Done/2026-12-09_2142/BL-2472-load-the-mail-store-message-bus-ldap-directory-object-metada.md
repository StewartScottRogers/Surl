---
id: BL-2472
title: Load the mail store, message bus, LDAP directory, object metadata index and DNS zones through ISurlStore.LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2471]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2472 — Load the mail store, message bus, LDAP directory, object metadata index and DNS zones through ISurlStore.LoadAsync

## Goal

The persisted built-in stores load through `ISurlStore.LoadAsync` from an `IStoreFolder` rooted at
`<data directory>/.surl/<folder>`, giving the same contents, failure messages and exit code as the
hand-written loaders: the message bus (`.surl/bus`, plus the old `.surl/mqtt/retained-messages`), the mail store
(`.surl/mail`), the LDAP directory (`.surl/ldap`), the object metadata index (`.surl/objects`) and the DNS zones
(`.surl/dns`).

## Context

ADR-0200 decision 2, ADR-0100 decision 2.3, ADR-0050 decision 7, ADR-0092 decision 1, ADR-0031 decision 6. Today
`SurlServerComposition.cs` has `LoadMessageBusAsync`, `LoadMailStoreAsync`, `LoadLdapServerAsync`,
`LoadObjectMetadataIndexAsync` and `LoadDnsZonesAsync`, each over its own `Compose*Files` (`MessageBusFiles`,
`MailStoreFiles`, `LdapDirectoryFile`, the index file, `DnsZoneFolder`) built on `IContentFileSystem`.

Add an `IStoreFolder` implementation over `IContentFileSystem` in `Surl.Composition`. Give each of the five
registrations a `LoadAsync` that does what its loader does today, failure text included. ADR-0200 decides the folder
names where they differ from the store name (for example `objects` for the index, `ldap` for `directory`, `dns` for
`zones`), and they stay exactly today's paths. The start still calls the old loaders. BL-2473 switches it.
`LoadAmqp0ExchangesAsync` stays as it is, because it loads after the servers are composed.

## Acceptance criteria

- [x] For each of the five stores, a test over an in-memory `IContentFileSystem` shows `LoadAsync` reads the same files the old loader reads and yields equal contents.
- [x] For each of the five, a test with a malformed file shows `LoadAsync` fails with the exact `<reason>` text the old loader gives, the text `surl: (37) Could not read <file>: <reason>` is built from.
- [x] A test shows the `IStoreFolder` over `IContentFileSystem` is rooted at `<data directory>/.surl/<folder>` and refuses a name that leaves it.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: a custom store persists under `--directory` through the same seam.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 2 (BL-2460): `LoadAsync(StoreLoadContext, ...)` throws `StoreLoadException(filePath, reason)` for a malformed file and the composition maps it to `surl: (37) Could not read <file>: <reason>`; folder names are exactly today's paths (`bus` with the legacy `mqtt/retained-messages` read through `StateRoot`, `mail`, `ldap` for directory, `objects` for content, `dns` for zones).
- 2026-12-09: Backlog -> Deferred. Split into BL-2500, BL-2506, BL-2507, BL-2508, BL-2509, BL-2510 so the folder and the five loads run in parallel (coordinator request 2026-12-09); close with close-split once all are Done
- 2026-12-09: Deferred -> Done. Closed by its parts, all Done: BL-2500, BL-2506, BL-2507, BL-2508, BL-2509, BL-2510
