---
id: BL-3181
title: Close GF-0007: Upstream test cases are skipped as postcheck
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3169]
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3181 — Close GF-0007: Upstream test cases are skipped as postcheck

## Goal

Gap finding GF-0007 is closed: a later gap analysis measures `postcheck` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0007, `Gap/Findings/GF-0007-upstream-test-cases-are-skipped-as-postcheck.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `postcheck`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, postcheck unmeasured (commit 1ffe549f, 2026-12-03): 6 cases skipped as postcheck.
- linux-x64, postcheck unmeasured (commit 48cba9ef, 2026-12-04): 6 cases skipped as postcheck.
- osx-arm64, postcheck unmeasured (commit ef451595, 2026-12-03): 14 cases skipped as postcheck.
- osx-x64, postcheck unmeasured (commit af88bd80, 2026-12-26): 6 cases skipped as postcheck.
- linux-arm64, postcheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as postcheck.
- win-arm64, postcheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as postcheck.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `postcheck` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- ADR-0251. The six cases still skipped `postcheck` (1013, 1014, 1022, 1023, 1026, 1027) check what `curl --version`,
  `--manual` or `--help` printed; no server is run and surl writes nothing they read, so none is played. The gap scripts
  count `postcheck` excluded, at most 6 on every platform; `UpstreamTestCasePostcheckSkipCountTests` holds the count.
- The first box holds for five platforms. The `osx-arm64` pass-rate row still says 14 (measured before BL-2341 played
  the other eight), so it stays unmeasured until BL-3169 moves that row from a run. Nothing else is left to do here:
  then tick the box and move to Done.

- Done 2026-12-30: BL-3169 moved the osx-arm64 row from CI run 52884560699 (commit 5436e453) (postcheck 6), so the gap script counts postcheck excluded on all six platforms.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Waiting for BL-3169 to re-measure the osx-arm64 pass-rate row; ADR-0251 and the postcheck exclusion landed
- 2026-12-30: Blocked -> Doing.
- 2026-12-30: Doing -> Done. postcheck excluded on all six platforms now the osx-arm64 row is re-measured
