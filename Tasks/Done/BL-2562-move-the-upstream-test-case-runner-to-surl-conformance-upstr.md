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
completed: 2026-12-10
---
# BL-2562 — Move the upstream test-case runner to Surl.Conformance.UpstreamTestCases

## Goal

The upstream test-case interpreter, its tests and the `UpstreamTestCases/` folder live in Surl.Conformance.UpstreamTestCases, with every reference to the path updated.

## Context

Plan C9 (section 3), S3 in section 2.2. Moves the interpreter for upstream curl's test cases (77 library files mention UpstreamTestCase), 52 test files, and the tracked `UpstreamTestCases/` folder (data, certs, SHA256SUMS, Import-UpstreamTestCases.ps1). Update the `data/` note in root CLAUDE.md, ci.yml, release.yml and the import script. The pinned-upstream harness stays in Surl.Conformance and the new library references it. Evidence: Conformance tests are the long pole on Linux (110 s and 41 s) and macOS (246 s and 94 s). Cannot run beside C8 (both edit root CLAUDE.md). Depends on BL-2552.

## Acceptance criteria

- [x] The interpreter (71 library files) and its tests (64 files) are in the new projects, moved with `git mv`. NOT MET as worded for the `UpstreamTestCases/` folder: it stays where it is on Stewart's hard rule (Notes).
- [x] Nothing names a stale path, because the data folder did not move: root CLAUDE.md, `.claude/settings.json`, `.gitattributes` and `.gitignore` stay right. `ci.yml`, `release.yml` and the folder README name the new test project (search in Notes).
- [x] The pass rate equals the last row of `Upstream-Test-Case-Pass-Rate.md`: win-x64 ran 1205 pass, 0 fail, no newly passing case, against 1205 listed in `upstream-test-cases-passing.win-x64.txt` and a last row of 1,205. Linux and macOS come from the CI run.
- [x] `ci.yml` was dispatched once with `dispatch-workflow.ps1` and the run passes on Windows, Linux and macOS: run 48677167359 on 56099e8df, success in all six jobs (build and test on three systems, upstream test cases on Linux and macOS).
- [x] `dotnet build Surl.slnx -warnaserror` is clean, fast tests pass, `ProtocolIsolationTests` pass, and `Measure-CodeQuality.ps1 -Library` for the new libraries (full assembly names) shows 100% line and branch coverage: `Surl.Conformance.UpstreamTestCases.UnitLibrary` 100/100, 493 members, 0 failing; `Surl.Conformance.UnitLibrary` 100/100, 312 members, 0 failing.

## Notes

Freeze area: `Conformance/*` (Tasks/Freeze.md, allowing BL-2562 and BL-2563 through).

The `UpstreamTestCases/` folder was not moved (hard rule from the coordinator pending Stewart: root CLAUDE.md and `.claude/settings.json` name `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/`). The new test project links it and copies it beside its assembly. Recorded in ADR-0206's Log with the library split and the helper links.

Repository-wide search (`git grep` for `Conformance.UnitTests/UpstreamTestCases`, outside Tasks and Planning): `.claude/settings.json`, `.gitattributes`, `.gitignore`, root `CLAUDE.md`, the two Conformance CLAUDE.md files, the folder README, the new test csproj and the Glossary. Every one names the folder, which is still there. `curl-port-phase-7.yml` filters `CurlPortBesideUpstreamCurl`, which stays in `Surl.Conformance.UnitTests`, so it needed no edit.

Left for C10 (BL-2563): the Curl-port tests still use `UpstreamTestCasesAgainstSurlTests.CaseRun` and `CaseClient`, `UpstreamTestCaseText` and `UnitTestInMemoryRunFiles` through a project reference, which is why those are public now.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Pushed 56099e8df (lock held 52 s, unmoved path); ci.yml dispatched, run 48677167359 passed all six jobs.
- 2026-12-10: Subagent started 16:35 local; the move, the csproj and workflow edits and the measurements done by about 17:05.
- 2026-12-10: Doing -> Done. The upstream test-case interpreter and its tests now live in Surl.Conformance.UpstreamTestCases; the data folder stays put; CI run 48677167359 passed on three systems
