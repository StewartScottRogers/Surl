---
id: BL-3206
title: Load the owners file in surl's mcp+stdio mode
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Console, Application/Surl.Console.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3206 — Load the owners file in surl's mcp+stdio mode

## Goal

In `mcp+stdio:` mode, owners and groups under `--directory` are loaded and kept as they are in the other modes.

## Context

Found while working BL-3131 (2026-12-31). `mcp+stdio:` builds its content store separately in `Surl.Composition` and does not load `<data directory>/.surl/owners` (ADR-0241 decision 2). Whether its tools can rename or delete files has not been checked; if they can, an owner record would stay on the old path.

## Acceptance criteria

- [x] A composition test shows an owner written under a folder is read by the `mcp+stdio:` content store, and a rename or delete through its tools (if any) updates the file; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

- The mode did not load `.surl/owners` or `.surl/links`; it now loads both by the call the other modes make, and a file that cannot be loaded ends surl with 37. Its tools (`list_directory`, `read_file`, `write_file`, `echo`) rename and delete nothing, so they rewrite neither file; loading the links matters because a read or write of a link path must reach the target. `Surl.Console` gained the one change that writes the failure, so it is added to `touches`.
- Coverage (Measure-CodeQuality.ps1): 0 failing members in Surl.Composition.UnitLibrary and Surl.Console.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. mcp+stdio: loads the owner and link records under --directory, and exits 37 when one cannot be loaded.
