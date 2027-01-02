---
id: BL-3182
title: Close GF-0008: Upstream test cases are skipped as precheck
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3182 — Close GF-0008: Upstream test cases are skipped as precheck

## Goal

Gap finding GF-0008 is closed: a later gap analysis measures `precheck` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0008, `Gap/Findings/GF-0008-upstream-test-cases-are-skipped-as-precheck.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `precheck`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, precheck unmeasured (commit 1ffe549f, 2026-12-03): 6 cases skipped as precheck.
- linux-x64, precheck unmeasured (commit 48cba9ef, 2026-12-04): 7 cases skipped as precheck.
- osx-arm64, precheck unmeasured (commit ef451595, 2026-12-03): 19 cases skipped as precheck.
- osx-x64, precheck unmeasured (commit af88bd80, 2026-12-26): 6 cases skipped as precheck.
- linux-arm64, precheck unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as precheck.
- win-arm64, precheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as precheck.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `precheck` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Decided in ADR-0252. `win-x64` is measured by a local run of `c93ca6a4` (1,232 passed, 0 failed; `precheck` 3, all excluded).
- Still to do, the first box: a `ci.yml` run of `factory/phase-1` must move the `linux-x64` and `osx-arm64` rows. On `linux-x64`
  it is also the first run of cases 518, 537, 678 and 1960 after their libtest `check`; add any that pass to the passing list,
  and file a task for any that fail. `osx-x64`, `linux-arm64` and `win-arm64` move only from the release workflow's
  conformance jobs; their `precheck` count is expected to be at most the bound then.
- 2026-12-31: [CI run 52921290418](https://github.com/StewartScottRogers/Surl/actions/runs/52921290418) (commit `686ee12f`)
  moved the `linux-x64` row (`precheck` 1: 307) and the `osx-arm64` row (`precheck` 3: 241, 307, 1083), both at most their
  bounds; cases 518, 537, 678 and 1960 pass on `linux-x64` and are listed. The first box stays unticked: the `osx-x64`
  (`precheck` 6), `linux-arm64` (4) and `win-arm64` (6) rows are above their bounds until the release workflow's
  conformance jobs measure them again.
- 2026-12-31: [release run 52947345088](https://github.com/StewartScottRogers/Surl/actions/runs/52947345088) (commit `48f645f6`) moved the
  last three rows: `precheck` is 3 on `osx-x64` and `win-arm64` and 1 on `linux-arm64`, each at its ADR-0252 bound. `Write-GapFindings.ps1 -DryRun` over the updated pass-rate page finds nothing
  unmeasured on the finding's platforms; the finding itself closes at a later gap analysis.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Needs a ci.yml run of factory/phase-1 to move the linux-x64 and osx-arm64 pass-rate rows and first run cases 518, 537, 678 and 1960; the other three rows move from the release workflow. Coordinator: dispatch or name a run.
- 2026-12-31: Still Blocked. The linux-x64 and osx-arm64 rows moved from run 52921290418; now waiting for a release.yml run's conformance jobs to move the osx-x64, linux-arm64 and win-arm64 rows.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Release run 52947345088 moved the osx-x64, linux-arm64 and win-arm64 rows; every case that ran passed.
