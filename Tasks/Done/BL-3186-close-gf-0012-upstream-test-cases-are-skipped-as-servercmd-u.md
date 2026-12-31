---
id: BL-3186
title: Close GF-0012: Upstream test cases are skipped as servercmd-unsupported:<command>
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3186 — Close GF-0012: Upstream test cases are skipped as servercmd-unsupported:<command>

## Goal

Gap finding GF-0012 is closed: a later gap analysis measures `servercmd-unsupported:<command>` as `match`, or `excluded` with a reason, on linux-x64.

## Context

- Finding: GF-0012, `Gap/Findings/GF-0012-upstream-test-cases-are-skipped-as-servercmd-unsupported-com.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: linux-x64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `servercmd-unsupported:<command>`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- linux-x64, servercmd-unsupported:<command> unmeasured (commit 48cba9ef, 2026-12-04): 27 cases skipped as servercmd-unsupported:<command>.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `servercmd-unsupported:<command>` measures `match` on linux-x64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The finding counted 27 cases at an older commit; [CI run 52921290418](https://github.com/StewartScottRogers/Surl/actions/runs/52921290418) on `linux-x64` skips 29: 28 `servercmd-unsupported:upgrade` (2300-2302, 2304, 2700-2723) and 1 `rtp:` (571, BL-3204). `NODATACONN` cases 594 and 1209 skip `disabled-upstream`, not this reason.
- Both commands are implemented as `sws.c` and `rtspd.c` at `curl-8_21_0` do them (ADR-0080, amendment of 2026-12-31). Nothing is excluded.
- Coverage measured 100% line and branch for the HTTP, RTSP and upstream-test-case libraries, no failing member.
- Left open: criterion 1 needs a ci.yml run on this commit, then the pass-rate rows and passing lists are updated from its artifact and any of the 29 cases that fails gets a task.

- 2026-12-31: [CI run 52938475663](https://github.com/StewartScottRogers/Surl/actions/runs/52938475663) (commit `1bff7638`): all 29
  cases (571, 2300-2302, 2304, 2700-2723) pass on `linux-x64` and are listed; the row's
  `servercmd-unsupported` count is 0, so the gap measurement, which reads that table, has no such item.
  GF-0012 itself closes only at a later gap analysis.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Needs a ci.yml run on factory/phase-1 (linux-x64 upstream test cases) to prove the upgrade and rtp: cases run; then update the pass-rate rows.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. CI run 52938475663: all 29 servercmd cases pass on linux-x64
