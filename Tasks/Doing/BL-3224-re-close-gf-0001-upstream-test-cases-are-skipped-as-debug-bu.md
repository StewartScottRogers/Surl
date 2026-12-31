---
id: BL-3224
title: Re-close GF-0001: Upstream test cases are skipped as debug-build
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance, Documentation/Conformance, Documentation/Planning/Decisions, UpstreamCurlBuilds.json, Build-DebugUpstreamCurl.ps1]
requirement: none
created: 2026-12-31
completed:
---
# BL-3224 — Re-close GF-0001: Upstream test cases are skipped as debug-build

## Goal

Gap finding GF-0001 is closed: a later gap analysis measures `debug-build` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

Every earlier task for GF-0001 (BL-3175) is Done, but the finding still measures open, so the gap was not closed.

- Finding: GF-0001, `Gap/Findings/GF-0001-upstream-test-cases-are-skipped-as-debug-build.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `debug-build`.
- Touches: the conformance projects, their documents and ADRs, and the Debug build's pins and script. Only the 2 `linux-x64` cases still measure unmeasured (run 2026-12-31_1615).
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, debug-build unmeasured (commit 1ffe549f, 2026-12-03): 50 cases skipped as debug-build.
- linux-x64, debug-build unmeasured (commit 48cba9ef, 2026-12-04): 44 cases skipped as debug-build.
- osx-arm64, debug-build unmeasured (commit ef451595, 2026-12-03): 50 cases skipped as debug-build.
- osx-x64, debug-build unmeasured (commit af88bd80, 2026-12-26): 50 cases skipped as debug-build.
- linux-arm64, debug-build unmeasured (commit e8c3fc95, 2026-12-26): 50 cases skipped as debug-build.
- win-arm64, debug-build unmeasured (commit e8c3fc95, 2026-12-26): 50 cases skipped as debug-build.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [ ] `debug-build` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [ ] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
