---
id: BL-2502
title: Describe the LDAP directory's operations in its registration and forward ComposedStores' directory members to it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Directory.cs, Application/Surl.Composition.UnitLibrary/LdapDirectoryStoreRegistration.cs, Application/Surl.Composition.UnitTests/LdapDirectoryStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2502 — Describe the LDAP directory's operations in its registration and forward ComposedStores' directory members to it

## Goal

The LDAP directory registration describes its seed and read operations as data (`add_entries`, `read_ldif`), and
`ComposedStores`' directory members are one-line forwards to it.

## Context

Part of BL-2483's split (coordinator request 2026-12-09). ADR-0200 decision 5, ADR-0158 and its Amendment 1,
ADR-0164 decision 9. Sources: `ReadDirectoryLdif` and both `SeedEntriesAsync` overloads in
`Application/Surl.Composition.UnitLibrary/ComposedStores.Directory.cs` (BL-2498 put them there); target
`LdapDirectoryStoreRegistration.cs`. Arguments are the typed member's parameters in snake_case; `keepOnReset` is the
`Flag` argument `keep_on_reset`. A directory not held because no `ldap` or `ldaps` listen URL serves it keeps today's
answers (`NotFound`, `InvalidOperationException` for a seed).

The `ldapServer` field stays in `ComposedStores.cs` until BL-2484. The typed members keep their signatures.
`SurlServerComposition.Start.cs` builds the list as `ISurlStore`s after BL-2469, so it needs no edit. Loading the
directory through `LoadAsync` is BL-2509's, which edits the same registration file after this task.

## Acceptance criteria

- [x] `LdapDirectoryStoreRegistration.Operations` describes `add_entries` and `read_ldif` with ADR-0200's kinds and arguments, and each directory member in `ComposedStores.Directory.cs` is a one-line forward.
- [x] `LdapDirectoryStoreTests`, `ComposedStoresDirectoryReadTests` and `ComposedControlTargetDirectoryReadTests` pass unchanged.
- [x] `LdapDirectoryStoreOperationsTests` run each operation through `ComposedStores.RunOperationAsync` (BL-2478) and show the same result, `Seeded` events and refusals as the typed member, `keep_on_reset` surviving a reset included, and no `userPassword` in a `read_ldif` result.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test seeds LDAP through the same generic call as any new store.
- `touches` is narrowed to three files so the store moves run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. LDAP directory describes add_entries and read_ldif; ComposedStores directory members forward to it
