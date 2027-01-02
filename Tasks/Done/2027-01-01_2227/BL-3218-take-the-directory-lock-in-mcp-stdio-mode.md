---
id: BL-3218
title: Take the --directory lock in mcp+stdio mode
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Console, Application/Surl.Console.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3218 — Take the --directory lock in mcp+stdio mode

## Goal

`surl mcp+stdio: --directory <path>` takes and holds `<path>/.surl/lock` as the other modes do (ADR-0031 decisions 4 and 7).

## Context

Found while working BL-3206 (2026-12-31). `McpStdioComposition.ServeAsync` takes no lock, so an `mcp+stdio:` session and another surl can serve, and write to, one data directory at once. See `SurlServerComposition.Locks.cs`; `Surl.Console` passes the lock seam.

## Acceptance criteria

- [x] A composition test shows `mcp+stdio:` refuses a `--directory` another instance holds, with the exit code and line the other modes give, and releases the lock when the session ends; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

`McpStdioComposition.ServeAsync` now probes `--directory` (37), takes its lock (124, 23) and holds it for the session, through optional seams the disk fills by default; `surl` passes its own. The probe was added with the lock, since taking the lock alone would create a missing directory (ADR-0031 decision 3). Tests: `McpStdioDirectoryLockTests`, `CommandLineRunnerMcpStdioTests`. Coverage: Surl.Composition and Surl.Console, 0 failing members.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. surl mcp+stdio: with --directory probes it, takes its .surl/lock and holds it for the session.
