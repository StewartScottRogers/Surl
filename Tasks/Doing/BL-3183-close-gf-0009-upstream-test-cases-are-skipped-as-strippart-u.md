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
completed:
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

- [ ] `strippart-unsupported` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [ ] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Backlog. Not started; a failing upstream case (BL-3194) is fixed first and they share files
- 2026-12-31: Backlog -> Doing.
