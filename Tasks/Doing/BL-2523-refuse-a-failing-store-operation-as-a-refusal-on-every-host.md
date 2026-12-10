---
id: BL-2523
title: Refuse a failing store operation as a refusal on every host and check every --seed before any runs
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2523 — Refuse a failing store operation as a refusal on every host and check every --seed before any runs

## Goal

A store operation that fails on bad input is a refusal on every host, and `--seed` either applies every item or
none of them, so a test's start never crashes and never leaves half its seeds on disk.

## Context

From the 2026-12-09 correctness review of the store refactor (verified scenarios):
1. `DnsZoneStoreRegistration.cs:31` (`add_zone`, and `SeedZoneAsync` lines 53-60): `DnsZoneSet.SeedZone` throws
   `DnsZoneFileException` (derives from `Exception`) for a malformed zone, a duplicate apex or a size bound, and the
   operation never turns it into `StoreOperationRefusedException`. So `--seed zones:add_zone;...` with a bad zone
   crashes `surl` with an unhandled exception instead of exit 2; `POST /v1/stores/zones/operations/add_zone` escapes
   `ControlRequestHandler` (the typed route answered 400/409, `ComposedControlTarget.cs:190`); `Surl.Api` throws a raw
   `DnsZoneFileException`; surl-mcp answers a JSON-RPC error instead of `isError`. A bus `publish`/`enqueue` seed whose
   save fails under `--directory` throws `IOException`, which also escapes `--seed`.
2. `SeedThenReturnAsync` (`SurlServerComposition.Start.cs:579-590`) does not dispose `start.Serving` when a seed throws,
   leaking TLS certificates and keys.
3. `CommandLineStoreSeeds.cs:23-33` checks each item only as it runs: `--directory D --seed mail:deliver;... --seed
   content:write_file;pth=/x` delivers and saves the mail, then refuses the start on the typo; each retry adds a copy.
4. `CommandLineStoreSeeds.cs:76` with the `create_folder` operation (`ContentStoreRegistration.cs` ~262-266): an
   existing folder answers `outcome: exists`, which is not accepted, so `--seed content:create_folder;path=/inbox`
   works once and refuses every later start against the same `--directory`.

## Acceptance criteria

- [ ] `add_zone` turns `DnsZoneFileException` into `StoreOperationRefusedException` with the zone loader's text; every
      other built-in operation that can throw on caller input is checked and does the same (list them in the Log).
- [ ] Tests for a malformed and a duplicate zone through `--seed` (exit 2, `--seed zones:add_zone: <reason>`), the control
      endpoint (409 or 400 as the typed route answered), `Surl.Api` (`SurlStoreOperationRefusedException`) and surl-mcp (`isError`).
- [ ] `--seed` resolves every item's store and operation, checks it is a seed and types its arguments before running
      any; a test shows a bad second item leaves the first unapplied under `--directory`.
- [ ] An `IOException` or `UnauthorizedAccessException` from a seed is a refusal (exit 2), and the serving is disposed
      whenever applying seeds throws.
- [ ] `create_folder` answering `exists` is accepted as done; the Log records whether `delete_file` answering `absent` is too, and why.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: a test suite's seeds are all-or-nothing and idempotent across restarts.

## Log

- 2026-12-09: Created by the coordinator from the correctness review (findings 1, 3, 4).
- 2026-12-09: Backlog -> Doing.
