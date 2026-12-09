---
id: BL-2489
title: Apply the command line's store seeds at start before any listener binds
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2484, BL-2488]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2489 — Apply the command line's store seeds at start before any listener binds

## Goal

`surl` applies each store seed from the command line or `-K` file, in order, through BL-2478's generic call after the
stores load and before any listener binds. A refused seed starts nothing and exits with ADR-0200's `SurlExitCode`
and message.

## Context

ADR-0200 decision 5, ADR-0158 decisions 3, 4 and 9 and Amendment 1 (how `Surl.Api`'s start-time seeds of the
keyspace, directory and zones are applied before binding and returned to by a reset). Wire this into
`SurlServerComposition.Start.cs`. ADR-0200 says whether `keepOnReset` applies, as for `Surl.Api`'s `StartTimeSeeds`.
A seed for a store the instance does not hold, for example `keyspace` with no `redis` listen URL, is refused as
ADR-0158 Amendment 1 refuses one. A seed never consults the fault plan.

`Surl.Api` parses its command line with `Surl.Cli` too, so its `AdditionalArguments` can carry the option. ADR-0200
says whether that is allowed. Nothing here edits `Surl.Api`.

## Acceptance criteria

- [ ] A test starts a composition with two seed items (a mail delivery and a file) and shows both present before the first listener binds, with `Seeded` events published in order.
- [ ] A test shows a seed refused by its store (an unknown mail recipient) ends the start with ADR-0200's exit code and message, with no listener bound.
- [ ] Tests show an unknown store, a store not held and an unknown operation each refused the same way.
- [ ] A test shows a whole-instance reset after start returns each seeded store to the state ADR-0200 decides.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies to the seeding itself. A pinned-curl proof of a seeded store being served
  is left to the `Integration` recipes. File one if ADR-0200 asks for it.
- Stand-in: a non-.NET suite starts `surl -K seeds.conf` and reads seeded mail over `imap://` at once.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): only `Seed` operations are accepted (`the operation 'read_file' of the store 'content' is a read, not a seed`); a refusal at start exits 2 (`FailedInit`, no new `SurlExitCode` member) with `surl: --seed <store>:<operation>: <reason>` and nothing bound; the option has no `keepOnReset` of its own, an operation with one names the argument `keep_on_reset`, and a reset returns each store to its configured state; `Surl.Api`'s `AdditionalArguments` may carry the option.
