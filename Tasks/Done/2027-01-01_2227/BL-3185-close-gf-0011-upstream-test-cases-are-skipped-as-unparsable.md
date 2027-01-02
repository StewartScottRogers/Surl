---
id: BL-3185
title: Close GF-0011: Upstream test cases are skipped as unparsable
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3185 — Close GF-0011: Upstream test cases are skipped as unparsable

## Goal

Gap finding GF-0011 is closed: a later gap analysis measures `unparsable` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0011, `Gap/Findings/GF-0011-upstream-test-cases-are-skipped-as-unparsable.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `unparsable`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, unparsable unmeasured (commit 1ffe549f, 2026-12-03): 4 cases skipped as unparsable.
- linux-x64, unparsable unmeasured (commit 48cba9ef, 2026-12-04): 4 cases skipped as unparsable.
- osx-arm64, unparsable unmeasured (commit ef451595, 2026-12-03): 4 cases skipped as unparsable.
- osx-x64, unparsable unmeasured (commit af88bd80, 2026-12-26): 4 cases skipped as unparsable.
- linux-arm64, unparsable unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as unparsable.
- win-arm64, unparsable unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as unparsable.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `unparsable` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

The four cases parse, as upstream reads them: a part outside every section is kept in `UpstreamTestCase.UnreadParts`
and nothing runs or checks it (ADR-0254). Nothing is excluded as `unparsable`. 758, 1569 and 1570 now skip `libtest`
where no libtests binary is pinned and run on `linux-x64`; 1614 skips `unittest`. The exclusions' `atMost` for those
two reasons grew to match.

Measured so far: only the `win-x64` row, from a local run (1,233 passed, none failed, `unparsable` 0). Coverage of
`Surl.Conformance.UpstreamTestCases.UnitLibrary`: no failing member.

Still needed, a ci.yml run (attempts=2) on `factory/phase-1`: move the `linux-x64`, `osx-arm64`, `osx-x64`,
`linux-arm64` and `win-arm64` pass-rate rows from it, and on `linux-x64` check that 758, 1569 and 1570 pass and add
them to `upstream-test-cases-passing.linux-x64.txt`. Then tick the first box.

- 2026-12-31: [CI run 52938475663](https://github.com/StewartScottRogers/Surl/actions/runs/52938475663) (commit `1bff7638`) moved
  the `linux-x64` and `osx-arm64` rows: `unparsable` is 0 on both and on `win-x64`, and 758, 1569 and 1570 pass on
  `linux-x64` and are listed. The first box stays unticked: the `osx-x64`, `linux-arm64` and `win-arm64` rows still
  count 4 and move only from the release workflow's conformance jobs.
- 2026-12-31: [release run 52947345088](https://github.com/StewartScottRogers/Surl/actions/runs/52947345088) (commit `48f645f6`) moved the
  last three rows: `unparsable` is 0 on `osx-x64`, `linux-arm64` and `win-arm64`, and so on all six. `Write-GapFindings.ps1 -DryRun` over the updated pass-rate page finds nothing
  unmeasured on the finding's platforms; the finding itself closes at a later gap analysis.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Needs a ci.yml run (attempts=2) on factory/phase-1: the pass-rate rows for linux-x64, osx-arm64, osx-x64, linux-arm64 and win-arm64 come from it, and linux-x64 must show 758, 1569 and 1570 passing
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Release run 52947345088 moved the osx-x64, linux-arm64 and win-arm64 rows; every case that ran passed.
