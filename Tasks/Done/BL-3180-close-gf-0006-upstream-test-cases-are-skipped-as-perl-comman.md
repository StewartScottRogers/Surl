---
id: BL-3180
title: Close GF-0006: Upstream test cases are skipped as perl-command
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3180 — Close GF-0006: Upstream test cases are skipped as perl-command

## Goal

Gap finding GF-0006 is closed: a later gap analysis measures `perl-command` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0006, `Gap/Findings/GF-0006-upstream-test-cases-are-skipped-as-perl-command.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `perl-command`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, perl-command unmeasured (commit 1ffe549f, 2026-12-03): 27 cases skipped as perl-command.
- linux-x64, perl-command unmeasured (commit 48cba9ef, 2026-12-04): 27 cases skipped as perl-command.
- osx-arm64, perl-command unmeasured (commit ef451595, 2026-12-03): 27 cases skipped as perl-command.
- osx-x64, perl-command unmeasured (commit af88bd80, 2026-12-26): 27 cases skipped as perl-command.
- linux-arm64, perl-command unmeasured (commit e8c3fc95, 2026-12-26): 27 cases skipped as perl-command.
- win-arm64, perl-command unmeasured (commit e8c3fc95, 2026-12-26): 27 cases skipped as perl-command.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `perl-command` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

All 27 cases (28 with disabled 1182) are perl scripts that check curl's own source tree, test runner or help text and start
no server, so none was made to run: they are excluded on every platform (ADR-0250). `Write-GapFindings.ps1 -DryRun`
would close GF-0006; the findings are written by the next gap analysis. No library changed, so no coverage to measure.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. perl-command cases are excluded from the gap score on every platform (ADR-0250); GF-0006 closes at the next gap analysis
