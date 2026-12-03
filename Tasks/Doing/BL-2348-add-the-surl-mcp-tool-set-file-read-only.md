---
id: BL-2348
title: Add the surl-mcp tool set_file_read_only
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2333]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2348 — Add the surl-mcp tool set_file_read_only

## Goal

The `surl-mcp` tool `set_file_read_only` marks or unmarks a stored file of a running server.

## Context

ADR-0198 decision 6 gives the name, arguments, result and errors. It calls the `Surl.Api` member BL-2333 adds.

## Acceptance criteria

- [ ] `set_file_read_only` takes `server_id`, `path` and `read_only` (all required) and returns `{"path", "read_only"}`, covered by tests in `Surl.Mcp.UnitTests`.
- [ ] Its errors match `delete_file`'s, each covered by a test.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
