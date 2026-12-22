---
id: BL-2613
title: Add a seeds field to surl-mcp's start_server
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2612]
touches: [Application/Surl.Mcp.UnitLibrary/StartServerTool.cs, Application/Surl.Mcp.UnitLibrary/StartTimeSeedArguments.cs, Application/Surl.Mcp.UnitTests/StartServerSeedTests.cs, Application/Surl.Mcp.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2613 — Add a seeds field to surl-mcp's start_server

## Goal

An agent starts a server with routes already in place: `start_server` takes `seeds`, an array of `--seed` items, and passes them to `SurlServerOptions.Seeds`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2. The `-from-an-agent` twins of the GraphQL, JSON-RPC, Connect and OTLP recipes say that `start_server` "has no way to answer a POST with a body". BL-2609 decides the field and BL-2612 adds `SurlServerOptions.Seeds`.

`StartTimeSeedArguments` already reads `redis_keys`, `directory_ldif` and `dns_zones` (see `Application/Surl.Mcp.UnitLibrary/CLAUDE.md`). Add `seeds` beside them, with a hand-written input schema entry: an array of strings, with `maxItems` 64 (as `cookies`; ADR-0201 amendment 2026-12-11, decision 7).

Oracle: upstream curl, for the HTTP answers (BL-2615). This task is host plumbing.

## Acceptance criteria

- [x] `start_server`'s input schema has `seeds` (an array of strings) with a description naming the `--seed` grammar and `list_store_operations`.
- [x] A test in `StartServerSeedTests.cs` starts an `http` server with `seeds: ["routes:add_route;method=POST;path=/rpc;status=200;content_type=application/json;body={\"jsonrpc\":\"2.0\",\"result\":1,\"id\":1}"]`. A POST to `/rpc` is answered with that body.
- [x] A test shows that `--seed` given in `arguments` still works as before.
- [x] A seed the store refuses is `isError` with its text. Nothing is left running, and no `MaxServers` slot is used (a test).
- [x] The `start_server` entry in `Application/Surl.Mcp.UnitLibrary/CLAUDE.md` names `seeds`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Mcp.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided `maxItems` 64; `--seed` words in `arguments` apply after `seeds`; no path member is added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. start_server takes seeds (at most 64 --seed items) and passes them to SurlServerOptions.Seeds before any --seed in arguments
