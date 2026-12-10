---
id: BL-2489
title: Apply the command line's store seeds at start before any listener binds
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478, BL-2479, BL-2480, BL-2488]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CommandLineStoreSeeds.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/SurlServerCompositionTests.Seeds.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2489 — Apply the command line's store seeds at start before any listener binds

## Goal

`surl` applies each store seed from the command line or `-K` file, in order, through BL-2478's generic call after the
stores load and before any listener binds. A refused seed starts nothing and exits with ADR-0200's `SurlExitCode`
and message.

## Context

ADR-0200 decision 5, ADR-0158 decisions 3, 4 and 9 and Amendment 1 (how `Surl.Api`'s start-time seeds of the
keyspace, directory and zones are applied before binding and returned to by a reset). Write the application in a
new internal `CommandLineStoreSeeds.cs` (each item through `ComposedStores.RunOperationAsync`, BL-2478) and call it
from `SurlServerComposition.Start.cs` once the stores are composed and before serving starts. The `content` and
`mail` operations the tests use are BL-2479's and BL-2480's. ADR-0200 says whether `keepOnReset` applies, as for `Surl.Api`'s `StartTimeSeeds`.
A seed for a store the instance does not hold, for example `keyspace` with no `redis` listen URL, is refused as
ADR-0158 Amendment 1 refuses one. A seed never consults the fault plan.

`Surl.Api` parses its command line with `Surl.Cli` too, so its `AdditionalArguments` can carry the option. ADR-0200
says whether that is allowed. Nothing here edits `Surl.Api`.

## Acceptance criteria

- [x] A test starts a composition with two seed items (a mail delivery and a file) and shows both present before the first listener binds, with `Seeded` events published in order.
- [x] A test shows a seed refused by its store (an unknown mail recipient) ends the start with ADR-0200's exit code and message, with no listener bound.
- [x] Tests show an unknown store, a store not held and an unknown operation each refused the same way.
- [x] A test shows a whole-instance reset after start returns each seeded store to the state ADR-0200 decides.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies to the seeding itself. A pinned-curl proof of a seeded store being served
  is left to the `Integration` recipes. File one if ADR-0200 asks for it.
- Stand-in: a non-.NET suite starts `surl -K seeds.conf` and reads seeded mail over `imap://` at once.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): only `Seed` operations are accepted (`the operation 'read_file' of the store 'content' is a read, not a seed`); a refusal at start exits 2 (`FailedInit`, no new `SurlExitCode` member) with `surl: --seed <store>:<operation>: <reason>` and nothing bound; the option has no `keepOnReset` of its own, an operation with one names the argument `keep_on_reset`, and a reset returns each store to its configured state; `Surl.Api`'s `AdditionalArguments` may carry the option.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on BL-2478 (the generic call), BL-2479 and BL-2480 (the `content` and `mail` operations its tests seed) and BL-2488 instead of BL-2484, since applying seeds needs `RunOperationAsync`, not a `ComposedStores` built from the registry; "a store not held" is the keyspace with no `redis` URL, which `RunOperationAsync` refuses whoever builds the list. Touches narrowed to `SurlServerComposition.Start.cs`, the new `CommandLineStoreSeeds.cs`, the project's `CLAUDE.md` and the new test file `SurlServerCompositionTests.Seeds.cs` (put every test there). It can now run while the loads (BL-2506 to BL-2510) run, as none of them touches `SurlServerComposition.Start.cs`.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered: CommandLineStoreSeeds applies --seed at start after ComposeServing; StoreArgumentValues.Given added; Composition and Abstractions measured 100% line and branch, 0 failing.
- 2026-12-09: Doing -> Done. --seed items are applied at start through RunOperationAsync before any listener binds; a refusal exits 2 with nothing bound; Composition and Abstractions libraries measured 100% line and branch.
