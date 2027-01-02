---
id: BL-3184
title: Close GF-0010: Upstream test cases are skipped as unittest
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3184 — Close GF-0010: Upstream test cases are skipped as unittest

## Goal

Gap finding GF-0010 is closed: a later gap analysis measures `unittest` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0010, `Gap/Findings/GF-0010-upstream-test-cases-are-skipped-as-unittest.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `unittest`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, unittest unmeasured (commit 1ffe549f, 2026-12-03): 81 cases skipped as unittest.
- linux-x64, unittest unmeasured (commit 48cba9ef, 2026-12-04): 81 cases skipped as unittest.
- osx-arm64, unittest unmeasured (commit ef451595, 2026-12-03): 81 cases skipped as unittest.
- osx-x64, unittest unmeasured (commit af88bd80, 2026-12-26): 81 cases skipped as unittest.
- linux-arm64, unittest unmeasured (commit e8c3fc95, 2026-12-26): 81 cases skipped as unittest.
- win-arm64, unittest unmeasured (commit e8c3fc95, 2026-12-26): 81 cases skipped as unittest.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `unittest` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

Excluded, not run (ADR-0253). The selector skips 81 cases as `unittest`, the same 81 on all six platforms. All 81
list no server but `file` or `none`, verify no protocol, upload or proxy bytes, and run a `units` or `tunits`
program in place of curl (checked by `UpstreamTestCaseUnitTestSkipCountTests`). The `tests/unit` and `tests/tunit`
sources at curl-8_21_0 were also read for network use: none reaches a server (`unit2600.c` performs a transfer over
a fake transport that opens no connection). `RunGapAnalysis.ps1 -DryRun -SkipMeasurement` scores the exclusion.

No CI run was made for this: the exclusion is in the gap scripts and the tests select from each platform's pin
feature lines, run on Windows. The finding closes only when a later gap analysis records it. No library changed,
so no coverage was measured.
## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. unittest cases are excluded from the gap score (ADR-0253); the finding closes when a later gap analysis records it
