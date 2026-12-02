---
id: BL-2293
title: Take a stores argument on surl-mcp's reset_server, snapshot_server and restore_server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2292]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2293 — Take a stores argument on surl-mcp's reset_server, snapshot_server and restore_server

## Goal

An agent names the stores that `reset_server`, `snapshot_server` and `restore_server` act on.

## Context

ADR-0195 decisions 2, 7 and 8 (`surl-mcp`). Each of `ResetServerTool`, `SnapshotServerTool` and `RestoreServerTool`
(`Application/Surl.Mcp.UnitLibrary`) gains the optional property `stores`: an array, `minItems` 1, whose items are the
enum `content`, `mail`, `bus`, `accounts`, `keyspace`, `directory`, `zones`, `exchanges`, `sessions`, `producers`,
`uploads`, `proxy_accounts`, `tls_srp_accounts` (the spelling `EventToolFilter`'s `store` property uses). Absent calls
the existing `SurlServer` member; present calls BL-2292's overload. One shared schema text and reader serve the three.
`RunningServerTool` already answers an `InvalidOperationException` as `isError`, which covers both of the ADR's
refusals. Results, snapshot IDs and the newest-4 shelf are unchanged.

The tool descriptions and XML docs say what a set does: only the named stores change, mail follows the accounts when
one of the two is named (decision 4), `content` and `uploads` are named separately, and a restore without `stores`
puts back the stores its snapshot holds (today's descriptions list every store as replaced or copied). Update the
project's `CLAUDE.md` to match.

Stand-in: the agent host's control of one store at a time; events and faults are unchanged.

## Acceptance criteria

- [x] The three tools' input schemas hold `stores` as described and their results are unchanged.
- [x] Tests in `Surl.Mcp.UnitTests` reset, snapshot and restore a named store and show another store keeps its contents.
- [x] Tests show an unheld store and a store not in the snapshot answered `isError` with ADR-0195's text, and an unknown name or empty array refused by the schema.
- [x] A test on a server started with a data directory resets `accounts` through `reset_server`.
- [x] The three descriptions state the set behaviour above and are pinned or asserted by tests.
- [x] `dotnet build` is clean and the fast tests pass with the library at 100% line and branch coverage.

## Notes

- Added internal StoreArguments (shared schema text and reader); the three tools call the BL-2292 overloads when stores is present. Tests in StoreSetToolsTests and ProgramTests; the data-directory test is Integration (uses disk). Project CLAUDE.md updated. No new decision needed beyond ADR-0195.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. reset_server, snapshot_server and restore_server take an optional stores set
