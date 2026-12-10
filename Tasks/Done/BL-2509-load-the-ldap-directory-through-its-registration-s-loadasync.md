---
id: BL-2509
title: Load the LDAP directory through its registration's LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2502, BL-2500]
touches: [Application/Surl.Composition.UnitLibrary/LdapDirectoryStoreRegistration.cs, Application/Surl.Composition.UnitTests/LdapDirectoryStoreLoadTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2509 — Load the LDAP directory through its registration's LoadAsync

## Goal

`LdapDirectoryStoreRegistration.LoadAsync` loads the LDAP directory from `<data directory>/.surl/ldap` through an
`IStoreFolder`, with the same entries and failure text as `SurlServerComposition.LoadLdapServerAsync`.

## Context

Part of BL-2472's split (coordinator request 2026-12-09). ADR-0200 decision 2 (folder name `ldap` for the store
`directory`), ADR-0100 decision 2.3, ADR-0158. Today's loader is `LoadLdapServerAsync` over
`ComposeLdapDirectoryFile` in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`, given the `ldap`
authentication policy and whether a TLS upgrade is available; read and call it or its helpers, do not edit that file.
The registration's operations are BL-2502's (this task follows it in the same file); the folder is BL-2500's
`ContentFileSystemStoreFolder`.

`LoadAsync` builds what the store holds from the folder; a registration built over an existing `LdapProtocolServer`
(as `ComposeStores` builds it today) keeps working. A directory that is registered but not held (no `ldap` URL)
still loads, as today (ADR-0200 decision 3). The start still calls the old loader: BL-2473 switches it. A malformed
file throws `StoreLoadException` whose `Reason` is exactly the old `(37)` text's reason.

## Acceptance criteria

- [x] A test over an in-memory `IContentFileSystem` holding `.surl/ldap` shows `LoadAsync` reads the file the old loader reads and yields the same entries (compared as `read_ldif` or `ExportDirectoryLdif` text).
- [x] A test with a malformed directory file shows `StoreLoadException` with the old loader's `<file>` and `<reason>`.
- [x] `LdapDirectoryStoreTests` and `LdapDirectoryStoreOperationsTests` pass unchanged.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: the directory persists through the seam a custom store uses.
- `touches` is narrowed to two files so the five loads run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. LDAP directory loads through its registration's LoadAsync over IStoreFolder
