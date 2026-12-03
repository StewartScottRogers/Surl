---
id: BL-2333
title: Let a Surl.Api test mark a stored file read-only
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2322, BL-2325]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Composition.UnitLibrary]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2333 — Let a Surl.Api test mark a stored file read-only

## Goal

`SurlServerFiles` gains the method BL-2320's ADR names that marks a stored file read-only and writable again, so a .NET test can prove its client handles a refused upload against an in-memory Surl.

## Context

Surl is a stand-in for other people's tests (root `CLAUDE.md`): "Controllable. Stores can be
seeded before a test". `Application/Surl.Api/SurlServerFiles.cs` has `PutAsync`, `DeleteAsync`,
`ReadAsync` and `ListAsync`, which go through `ComposedStores` in
`Application/Surl.Composition.UnitLibrary/ComposedStores.cs` (e.g. `SeedFileAsync` is a one-line
pass-through to `ContentStore.SeedFileAsync`). BL-2322 adds the `ContentStore` control member; this
task adds the one-line `ComposedStores` pass-through (the third project in `touches`, a registration
only) and the public `Surl.Api` method with its XML docs. `ListAsync`'s entries gain the read-only
flag if the ADR says so.

Cross-protocol scenario this opens: mark a file read-only, see an HTTP `PUT` refused with 403 (BL-2325)
and the same file still readable over HTTP `GET` with its old bytes.

Stand-in: uses the shared content store; publishes on the event stream whatever BL-2322 publishes
for marking a file (assert it if anything); a reset clears or keeps the flag as BL-2322 implements.

## Acceptance criteria

- [x] `SurlServerFiles` has the ADR's method (name, parameters, return and exceptions as the ADR says) documented with XML comments; a missing path and a folder are refused as the ADR says, each shown by a `Surl.Api.UnitTests` test.
- [x] A `Surl.Api.UnitTests` test starts an in-memory server with `http` and `--allow-uploads` on port 0, marks a seeded file read-only, sees `PUT` answered 403 over HTTP/1.1, reads the old bytes back with `GET` and with `ReadAsync`, then marks it writable and sees `PUT` answered 204.
- [x] If the ADR gives `ListAsync` entries a read-only flag, a test asserts it.
- [x] `dotnet build Application/Surl.Api -warnaserror` is clean; `Surl.Api` keeps 100% line and branch coverage, complexity at most 10, CRAP at most 30; the public API baseline or docs file the project keeps (if any) lists the new member.

## Notes

The control endpoint follows in BL-2334. `Surl.Mcp` (a tool to mark a file read-only) is left to
the ADR: if it decides one, file it then.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: SurlFolderEntry and ComposedFolderEntry also gain IsReadOnly (decision 6).
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Files.SetReadOnlyAsync marks a stored file read-only/writable; SurlFolderEntry.IsReadOnly; proved over HTTP PUT 403/204
