---
id: BL-3177
title: Close GF-0003: Upstream test cases are skipped as feature-missing:<name>
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3177 — Close GF-0003: Upstream test cases are skipped as feature-missing:<name>

## Goal

Gap finding GF-0003 is closed: a later gap analysis measures `feature-missing:<name>` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0003, `Gap/Findings/GF-0003-upstream-test-cases-are-skipped-as-feature-missing-name.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `feature-missing:<name>`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, feature-missing:<name> unmeasured (commit 1ffe549f, 2026-12-03): 143 cases skipped as feature-missing:<name>.
- linux-x64, feature-missing:<name> unmeasured (commit 48cba9ef, 2026-12-04): 59 cases skipped as feature-missing:<name>.
- osx-arm64, feature-missing:<name> unmeasured (commit ef451595, 2026-12-03): 16 cases skipped as feature-missing:<name>.
- osx-x64, feature-missing:<name> unmeasured (commit af88bd80, 2026-12-26): 16 cases skipped as feature-missing:<name>.
- linux-arm64, feature-missing:<name> unmeasured (commit e8c3fc95, 2026-12-26): 16 cases skipped as feature-missing:<name>.
- win-arm64, feature-missing:<name> unmeasured (commit e8c3fc95, 2026-12-26): 127 cases skipped as feature-missing:<name>.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `feature-missing:<name>` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

Done and on `factory/phase-1` (ADR-0247):

- A case the reference build skips `feature-missing:` now runs with another pinned build of the release (static build on `win-x64`, OpenLDAP build on `linux-x64`); CI's Linux upstream-test-case job builds the OpenLDAP build.
- Local `win-x64` run of the change: 1,232 run, 1,232 passed, 0 failed, 781 skipped, 116 of them `feature-missing` (was 1,205 passed, 143).
- `behaviour-exclusions.json` excludes what no pin can run: 116 `win-x64`, 127 `win-arm64`, 16 `linux-arm64` and macOS.

Left to do:

1. `win-x64` row and `upstream-test-cases-passing.win-x64.txt` are NOT updated: the permission system refused the lane's command that copied the run's passing list over the committed one. Someone allowed to do it reruns `dotnet test -c Release Conformance/Surl.Conformance.UpstreamTestCases.UnitTests --filter "TestCategory=Integration&TestCategory=UpstreamTestCases"`, copies the run's list and updates the row. Until then 143 stays unmeasured.
2. `linux-x64`: needs a `ci.yml` run of `factory/phase-1` (not dispatched by the lane: run 52871350064 was in progress). Then update its row and list and add its exclusion (`feature-missing:<name>`, `atMost` 69, ADR-0247 decision 4).

- Done 2026-12-30: items 1 and 2 above. win-x64 row from a local run at 7d433689 (116 feature-missing, 1,232 passed); linux-x64 row from CI run 52884560699 (commit 5436e453) (71), excluded at most 71 (ADR-0248). The gap script counts it excluded on all six platforms.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Code and ADR-0247 landed. Waiting on the coordinator: (1) update the win-x64 pass-rate row and passing list from a local run (the lane's copy was refused by permission); (2) a ci.yml run of factory/phase-1 after run 52871350064 for the linux-x64 row, then add its exclusion.
- 2026-12-30: Blocked -> Doing.
- 2026-12-30: Doing -> Done. win-x64 and linux-x64 rows re-measured; feature-missing excluded on all six platforms
