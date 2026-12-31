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
completed:
---
# BL-3218 — Take the --directory lock in mcp+stdio mode

## Goal

`surl mcp+stdio: --directory <path>` takes and holds `<path>/.surl/lock` as the other modes do (ADR-0031 decisions 4 and 7).

## Context

Found while working BL-3206 (2026-12-31). `McpStdioComposition.ServeAsync` takes no lock, so an `mcp+stdio:` session and another surl can serve, and write to, one data directory at once. See `SurlServerComposition.Locks.cs`; `Surl.Console` passes the lock seam.

## Acceptance criteria

- [ ] A composition test shows `mcp+stdio:` refuses a `--directory` another instance holds, with the exit code and line the other modes give, and releases the lock when the session ends; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
