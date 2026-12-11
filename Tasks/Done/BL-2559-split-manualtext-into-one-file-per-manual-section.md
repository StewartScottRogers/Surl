---
id: BL-2559
title: Split ManualText into one file per manual section
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2558]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2559 — Split ManualText into one file per manual section

## Goal

ManualText is split into one file per manual section, with output byte-identical.

## Context

Plan B2 (section 3) and N5 (section 2.1). Evidence (section 1.4): ManualText.cs is 937 lines with 75 commits in 60 days, and its tests the same. Split per manual section into partials. Behaviour-neutral: byte diff of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource before and after. Depends on BL-2558.

## Acceptance criteria

- [x] ManualText is one partial file per manual section; ManualText tests are split to match.
- [x] Output of `surl --help all`, `surl --aihelp all`, `surl --manual`, `surl --version` and the MCP aihelp resource is byte-identical before and after (recorded in Notes).
- [x] `ManualTextTests`, `HelpTextTests` and the aihelp completeness tests pass.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` shows 100% line and branch coverage.

## Log

Freeze area: `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary` (Tasks/Freeze.md, see BL-2558).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivery started 16:47 (local) in a worktree. Oracle (Z:\repos\Surl.lanes\split-oracle, --no-incremental Release build of surl and surl-mcp): after-b2\ has 57 files (help, aihelp overview, every topic and all, manual, version, MCP resources); all 57 SHA-256 identical to before\. ManualText is 37 partial files in ManualText\ (one per manual section, expression-bodied properties spread in order by ManualText.cs); ManualTextTests is 37 matching partial files. Surl.Cli.UnitTests 2148 passed; Measure-CodeQuality -Library Surl.Cli.UnitLibrary: 0 failing members.
- 2026-12-10: Doing -> Done. ManualText is 37 partial files, one per manual section; output byte-identical on 57 oracle files
