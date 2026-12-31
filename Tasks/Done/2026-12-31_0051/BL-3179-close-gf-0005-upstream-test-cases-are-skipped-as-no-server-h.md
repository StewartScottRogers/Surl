---
id: BL-3179
title: Close GF-0005: Upstream test cases are skipped as no-server-half
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitTests, Documentation/Conformance, Gap]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3179 — Close GF-0005: Upstream test cases are skipped as no-server-half

## Goal

Gap finding GF-0005 is closed: a later gap analysis measures `no-server-half` as `match`, or `excluded` with a reason, on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64.

## Context

- Finding: GF-0005, `Gap/Findings/GF-0005-upstream-test-cases-are-skipped-as-no-server-half.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Medium.
- Platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `no-server-half`.
- Touches: the coordinator's estimate, since a gap finding names no files; add any other file you must change. If these cases can never run against surl, record that in an ADR and exclude the reason in the gap scripts.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- win-x64, no-server-half unmeasured (commit 1ffe549f, 2026-12-03): 88 cases skipped as no-server-half.
- linux-x64, no-server-half unmeasured (commit 48cba9ef, 2026-12-04): 88 cases skipped as no-server-half.
- osx-arm64, no-server-half unmeasured (commit ef451595, 2026-12-03): 87 cases skipped as no-server-half.
- osx-x64, no-server-half unmeasured (commit af88bd80, 2026-12-26): 88 cases skipped as no-server-half.
- linux-arm64, no-server-half unmeasured (commit e8c3fc95, 2026-12-26): 88 cases skipped as no-server-half.
- win-arm64, no-server-half unmeasured (commit e8c3fc95, 2026-12-26): 88 cases skipped as no-server-half.

Suggestion, copied from the finding:

Make these cases run and pass, then update the pass-rate rows.

## Acceptance criteria

- [x] `no-server-half` measures `match` on win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The gap scripts count no-server-half excluded on every platform, at most 122 on linux-x64 and 88 elsewhere (ADR-0249).
