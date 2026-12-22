---
id: BL-2840
title: Let start_server take --named-pipe and report named_pipe (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2839]
touches: [Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitLibrary/StartServerTool.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2840 — Let start_server take --named-pipe and report named_pipe (ADR-0217)

## Goal

start_server accepts --named-pipe, treats a pipe as local for StartServerSafetyCheck, refuses fixed names outside the surl- prefix unless the host allows, and reports named_pipe (ADR-0217 decision 10).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] The safety check and tool results are covered 100% by fast tests; the surl-mcp tool description and aihelp mention the option.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. start_server takes --named-pipe (local; fixed names need surl- prefix or *) and reports named_pipe in start_server and list_servers
