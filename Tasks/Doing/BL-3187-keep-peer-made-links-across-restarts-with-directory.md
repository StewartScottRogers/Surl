---
id: BL-3187
title: Keep peer-made links across restarts with --directory
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3112]
touches: [Foundation/Surl.Content.UnitLibrary/ContentStore.Links.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.cs, Foundation/Surl.Content.UnitLibrary/CLAUDE.md, Foundation/Surl.Content.UnitTests/ContentStoreLinksPersistenceTests.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3187 — Keep peer-made links across restarts with --directory

## Goal

With `--directory`, links a peer made are still there after `surl` restarts.

## Context

Part of BL-3090; ADR-0242 decision 9. They persist in `<data directory>/.surl/links`, rewritten whole through a temporary file and `MoveFileReplacing`; this task pins the bytes. BL-3112 keeps them in memory.

## Acceptance criteria

- [ ] A test shows a link made through one `ContentStore` is followed by a new one over the same file system.
- [ ] A removed or renamed link is so in the new store too, and the file's byte format is documented in the code and pinned by a test.
- [ ] A malformed `links` file stops the start as the other stored state does.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Content.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
