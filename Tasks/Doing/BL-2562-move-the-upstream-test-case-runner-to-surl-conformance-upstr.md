---
id: BL-2562
title: Move the upstream test-case runner to Surl.Conformance.UpstreamTestCases
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2552]
touches: [Conformance, CLAUDE.md, .github/workflows/ci.yml, .github/workflows/release.yml]
requirement: none
created: 2026-12-10
completed:
---
# BL-2562 — Move the upstream test-case runner to Surl.Conformance.UpstreamTestCases

## Goal

The upstream test-case interpreter, its tests and the `UpstreamTestCases/` folder live in Surl.Conformance.UpstreamTestCases, with every reference to the path updated.

## Context

Plan C9 (section 3), S3 in section 2.2. Moves the interpreter for upstream curl's test cases (77 library files mention UpstreamTestCase), 52 test files, and the tracked `UpstreamTestCases/` folder (data, certs, SHA256SUMS, Import-UpstreamTestCases.ps1). Update the `data/` note in root CLAUDE.md, ci.yml, release.yml and the import script. The pinned-upstream harness stays in Surl.Conformance and the new library references it. Evidence: Conformance tests are the long pole on Linux (110 s and 41 s) and macOS (246 s and 94 s). Cannot run beside C8 (both edit root CLAUDE.md). Depends on BL-2552.

## Acceptance criteria

- [ ] The interpreter, its 52 test files and the `UpstreamTestCases/` folder are in the new projects, moved with `git mv`.
- [ ] Root CLAUDE.md's `data/` note, ci.yml, release.yml and the import script name the new path; no stale path remains (a repository-wide search is recorded in Notes).
- [ ] The pass rate equals the last row of `Upstream-Test-Case-Pass-Rate.md`, compared case for case with `upstream-test-cases-passing.*.txt`.
- [ ] `ci.yml` was dispatched once with `dispatch-workflow.ps1` and the run passes on Windows, Linux and macOS.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean, fast tests pass, `ProtocolIsolationTests` pass, and `Measure-CodeQuality.ps1 -Library` for the new libraries (full assembly names) shows 100% line and branch coverage.

## Notes

Freeze area: `Conformance/*` (Tasks/Freeze.md, allowing BL-2562 and BL-2563 through).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
