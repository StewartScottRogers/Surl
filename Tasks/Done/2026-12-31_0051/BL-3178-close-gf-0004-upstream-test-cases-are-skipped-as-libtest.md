---
id: BL-3178
title: Close GF-0004: Upstream test cases are skipped as libtest
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3178 — Close GF-0004: Upstream test cases are skipped as libtest

## Goal

Gap finding GF-0004 is closed: a later gap analysis measures `libtest` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0004, `Gap/Findings/GF-0004-upstream-test-cases-are-skipped-as-libtest.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `libtest`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, libtest unmeasured (commit 1ffe549f, 2026-12-03): 349 cases skipped as libtest.
- linux-x64, libtest unmeasured (commit 48cba9ef, 2026-12-04): 116 cases skipped as libtest.
- osx-arm64, libtest unmeasured (commit ef451595, 2026-12-03): 350 cases skipped as libtest.
- osx-x64, libtest unmeasured (commit af88bd80, 2026-12-26): 350 cases skipped as libtest.
- linux-arm64, libtest unmeasured (commit e8c3fc95, 2026-12-26): 350 cases skipped as libtest.
- win-arm64, libtest unmeasured (commit e8c3fc95, 2026-12-26): 350 cases skipped as libtest.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `libtest` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

Decided in ADR-0248. On `linux-x64`, where the libtests binary is pinned, every `lib` program case is now played (ADR-0174 stage 3 included), so no case there skips `libtest`. On the five other platforms no libtests binary is pinned (a new build needs Stewart's approval), so `libtest` counts excluded: at most 349 on `win-x64`, 350 on the others. `linux-x64` debug-build exclusion is now at most 2 (cases 96 and 558); its feature-missing residue is 71 (1589 and 1647 added).

The first box stays open for `linux-x64` only: its row (116) moves when a `ci.yml` run on `factory/phase-1` holds this change. Then copy that run's `upstream-test-cases-passing.linux-x64.txt` and update the row and skip table (Upstream-Test-Case-Pass-Rate.md, "To raise a platform's count"), and file tasks for stage 3 cases that fail. BL-3175 and BL-3177 wait for the same run.

- Done 2026-12-30: linux-x64 row moved from CI run 52884560699 (commit 5436e453); no case there skips libtest. Failing newly-run cases: BL-3194 to BL-3198; RTSP server half: BL-3199.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Waiting for a ci.yml run on factory/phase-1 (not yet dispatched) to move the linux-x64 libtest row; the other five platforms count libtest excluded (ADR-0248)
- 2026-12-30: Blocked -> Doing.
- 2026-12-30: Doing -> Done. linux-x64 row re-measured; libtest is zero there and excluded elsewhere
