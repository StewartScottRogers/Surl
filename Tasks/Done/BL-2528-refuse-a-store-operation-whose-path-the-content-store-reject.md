---
id: BL-2528
title: Refuse a store operation whose path the content store rejects instead of crashing
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitTests, Application/Surl.Control.UnitTests]
requirement: FR-061
created: 2026-12-10
completed: 2026-12-10
---
# BL-2528 — Refuse a store operation whose path the content store rejects instead of crashing

## Goal

A content store operation given a path the store rejects is a refusal on every host: `--seed` exits 2 with
`surl: --seed content:put_file: <reason>`, the control endpoint answers 409, `Surl.Api` throws
`SurlStoreOperationRefusedException` and surl-mcp answers `isError`. No host ever sees an unhandled exception.

## Context

Reproduced by the 2026-12-10 conformance audit on `Release\surl.exe` at `cfce1bb74`:
`surl http://127.0.0.1:19082 --seed "content:put_file;request_path=/../x.txt;contents=a"` dies with an unhandled
`System.ArgumentException` (exit 0xE0434352 on Windows, 134 on Linux), with or without `--directory`. The same for
`request_path=/a/../b` (DotSegment), an empty `request_path` (NotRooted) and `/a:b?c` (ColonInSegment).
`create_folder`/`delete_file` on `/../...` and `put_file` on `/.hidden` or `/` already refuse with exit 2.

Stack: `ContentStore.MapForTheTest` (`Foundation/Surl.Content.UnitLibrary/ContentStore.Control.cs:314`) from
`SeedFileAsync` (line 72) from the `put_file` delegate (`Application/Surl.Composition.UnitLibrary/ContentStoreRegistration.cs:226`).
`ComposedStores.RunOperationAsync` (`ComposedStores.Operations.cs:52-58`) turns only `IOException` and
`UnauthorizedAccessException` into a refusal, and `CommandLineStoreSeeds.cs:43-52` catches only
`StoreOperationRefusedException`; the up-front `--seed` check (BL-2523) does not check paths.

## Acceptance criteria

- [x] `put_file`, and every other content operation that maps a request path, refuses a path the store rejects with
      `StoreOperationRefusedException` in the words the other content refusals use; list the operations checked in the Log.
- [x] Every other built-in store operation is checked for an `ArgumentException` (or other non-refusal) reachable from
      caller input, and each found is turned into a refusal at its operation, not by a blanket catch; list them in the Log.
- [x] Tests: `--seed` exits 2 for each of the four paths above (beside `SurlServerCompositionTests.SeedChecks.cs`); the
      control endpoint (409), `Surl.Api` (`SurlStoreOperationRefusedException`) and surl-mcp (`isError`) refuse `/../x.txt`.
- [x] Where a path can be checked without running the operation, the up-front `--seed` check refuses it before any seed runs.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` (and any other library whose production code
      changes) reports 0 failing members.

## Notes

- No wire byte changes; no upstream curl measurement applies.
- The audit's second note (POP3 `LIST` 42 vs `RETR` 44 for a message with no final CRLF) is not filed: RFC 1939's
  size is the message's octets, and the CRLF `RETR` adds before the terminating `.` belongs to the multi-line
  response, not the message (decided by the coordinator).

## Log

- 2026-12-10: Created by the coordinator from the conformance audit (finding 1).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered. Checked for a path the store rejects: put_file, delete_file, set_read_only, create_folder now refuse via NamableRequestPath (read_file and list_folder already answered outcome=refused). Other operations audited by probing --seed: bus publish and enqueue, mail deliver, zones add_zone, directory add_entries and the account operations already refuse; Redis set_key threw StoreArgumentException at run time (database, key, expiry), now a --seed refusal (exit 2), still 400 on the control endpoint. --seed refuses a bad path up front through the new StoreOperation.CheckArguments. Measured 0 failing members: Surl.Composition.UnitLibrary, Surl.Protocol.Abstractions.UnitLibrary.
- 2026-12-10: Doing -> Done. A content store operation given a path the store rejects is a refusal on every host, not a crash
