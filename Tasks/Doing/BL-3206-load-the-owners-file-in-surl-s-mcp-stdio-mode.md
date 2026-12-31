---
id: BL-3206
title: Load the owners file in surl's mcp+stdio mode
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-31
completed:
---
# BL-3206 — Load the owners file in surl's mcp+stdio mode

## Goal

In `mcp+stdio:` mode, owners and groups under `--directory` are loaded and kept as they are in the other modes.

## Context

Found while working BL-3131 (2026-12-31). `mcp+stdio:` builds its content store separately in `Surl.Composition` and does not load `<data directory>/.surl/owners` (ADR-0241 decision 2). Whether its tools can rename or delete files has not been checked; if they can, an owner record would stay on the old path.

## Acceptance criteria

- [ ] A composition test shows an owner written under a folder is read by the `mcp+stdio:` content store, and a rename or delete through its tools (if any) updates the file; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
