---
id: BL-3183
title: Close GF-0009: Upstream test cases are skipped as strippart-unsupported
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3183 — Close GF-0009: Upstream test cases are skipped as strippart-unsupported

## Goal

Gap finding GF-0009 is closed: a later gap analysis measures `strippart-unsupported` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0009, `Gap/Findings/GF-0009-upstream-test-cases-are-skipped-as-strippart-unsupported.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `strippart-unsupported`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, strippart-unsupported unmeasured (commit 1ffe549f, 2026-12-03): 1 cases skipped as strippart-unsupported.
- linux-x64, strippart-unsupported unmeasured (commit 48cba9ef, 2026-12-04): 1 cases skipped as strippart-unsupported.
- osx-arm64, strippart-unsupported unmeasured (commit ef451595, 2026-12-03): 1 cases skipped as strippart-unsupported.
- osx-x64, strippart-unsupported unmeasured (commit af88bd80, 2026-12-26): 1 cases skipped as strippart-unsupported.
- linux-arm64, strippart-unsupported unmeasured (commit e8c3fc95, 2026-12-26): 1 cases skipped as strippart-unsupported.
- win-arm64, strippart-unsupported unmeasured (commit e8c3fc95, 2026-12-26): 1 cases skipped as strippart-unsupported.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `strippart-unsupported` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- 2026-12-31: The one case is 1286. `UpstreamTestCaseStripSortedList` applies its `<strippart>` line in C# (ADR-0080, amendment 2026-12-31); it passes on win-x64 (1,233 of 1,233, commit d852dbf0) and the win-x64 row and passing list are updated. Library coverage 100% line and branch.
- Open: linux-x64, osx-arm64, osx-x64, linux-arm64 and win-arm64 need a ci.yml run of factory/phase-1 at d852dbf0 or later; then add 1286 to their passing lists and update their rows. GF-0009 closes only at a later gap analysis.

- 2026-12-31: [CI run 52938475663](https://github.com/StewartScottRogers/Surl/actions/runs/52938475663) (commit `1bff7638`): 1286 passes on
  `linux-x64` and `osx-arm64`; their rows and passing lists are updated, and `strippart-unsupported` is 0 on
  `win-x64`, `linux-x64` and `osx-arm64`. The first box stays unticked: the `osx-x64`, `linux-arm64` and `win-arm64`
  rows still count 1 and move only from the release workflow's conformance jobs.
- 2026-12-31: [release run 52947345088](https://github.com/StewartScottRogers/Surl/actions/runs/52947345088) (commit `48f645f6`) moved the
  last three rows: 1286 passes on `osx-x64`, `linux-arm64` and `win-arm64` and joins their passing lists, and `strippart-unsupported` is 0 on all six. `Write-GapFindings.ps1 -DryRun` over the updated pass-rate page finds nothing
  unmeasured on the finding's platforms; the finding itself closes at a later gap analysis.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Backlog. Not started; a failing upstream case (BL-3194) is fixed first and they share files
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Waiting for a ci.yml run of factory/phase-1 at d852dbf0 or later to add case 1286 to the linux-x64, osx-arm64, osx-x64, linux-arm64 and win-arm64 passing lists and rows; win-x64 done
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Release run 52947345088 moved the osx-x64, linux-arm64 and win-arm64 rows; every case that ran passed.
