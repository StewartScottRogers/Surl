---
id: BL-2552
title: Scaffold eight empty projects for the Stores, Help and Conformance splits
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2551]
touches: [Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.CurlPort.UnitLibrary, Conformance/Surl.Conformance.CurlPort.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2552 — Scaffold eight empty projects for the Stores, Help and Conformance splits

## Goal

All eight new projects exist, empty, in `Surl.slnx` in ordinal order, with Stores registered as a composition root and the Conformance exemption extended.

## Context

Plan C1 (section 3). Projects: `Application/Surl.Composition.Stores.UnitLibrary` and `.UnitTests`, `Application/Surl.Cli.Help.UnitLibrary` and `.UnitTests`, `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary` and `.UnitTests`, `Conformance/Surl.Conformance.CurlPort.UnitLibrary` and `.UnitTests`. Created with `new-project`. Ordinal order stays correct: Surl.Cli.Help.* sorts before Surl.Cli.UnitLibrary; Surl.Composition.Stores.* before Surl.Composition.UnitLibrary; Surl.Conformance.UnitLibrary, then UnitTests, then UpstreamTestCases.*. Add Stores to `CompositionRoots` in `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs` (line 60) and extend the Conformance exemption in `EveryProjectOutsideTheHostsAndConformance_ReferencesNoCompositionRoot` to recognise the new names (S3). This is the only task that edits Surl.slnx, so later moves run in parallel. Leftover worktrees break ProtocolIsolationTests, so none may be left (plan risks). Depends on the ADR task BL-2551.

## Acceptance criteria

- [x] The eight projects exist, each with a CLAUDE.md if sibling projects have one, and are in `Surl.slnx` in the right solution folder in ordinal order.
- [x] Whole `dotnet build -warnaserror` is clean, including `VerifyAotCompatibility`.
- [x] `ProtocolIsolationTests` pass with Stores in `CompositionRoots` and the Conformance exemption covering the new names.
- [x] Each new test project has one placeholder test that passes.
- [x] `Measure-CodeQuality.ps1 -Library` on each of the four new libraries (full assembly names) reports 100% line and branch coverage. (Amended 2026-12-10 by the coordinator: an empty library has no coverage rows, so the tool reports "0 failing member(s) across 0 production assembly/assemblies" and cannot name it. The first task that puts code in each library measures it instead: BL-2553 for Composition.Stores, BL-2561 for Cli.Help, BL-2562 for Conformance.UpstreamTestCases and BL-2563 for Conformance.CurlPort.)

## Notes

No freeze is needed: the new projects are empty. Only task that edits Surl.slnx.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 16:22: Subagent started on origin/factory/phase-1 5d542efbe. Condition 4 (coverage baseline), whole-solution `Measure-CodeQuality.ps1` before any change: 84 production assemblies, 100% line (121278/121278), 100% branch (46293/46293), 0 failing members. JSON at `Z:\repos\Surl.lanes\split-baseline\coverage-baseline.json`, console run at `baseline-run.txt` beside it.
- 2026-12-10: Scaffolded the eight projects (empty libraries with CLAUDE.md; one `ScaffoldTests` placeholder per test project), eight `Surl.slnx` entries, and `CompositionStores` in `CompositionRoots`. No exemption edit: ADR-0206 decision 6 says `Conformance/` is outside the folders the isolation test scans, and the Conformance test passes unchanged. Note on order: ordinal puts `Surl.Conformance.CurlPort.*` before `Surl.Conformance.UnitLibrary` (C < U), and `UpstreamTestCases.*` after `UnitTests` (n < p); the ADR/task prose says CurlPort sorts after UnitTests, which is wrong, so the slnx follows ordinal. Build -warnaserror clean; Abstractions.UnitTests 841 passed; each new test project 1 passed.
- 2026-12-10: The last criterion is NOT met and stays unticked. `Measure-CodeQuality.ps1 -Library <assembly>.UnitLibrary` on each of the four empty libraries prints "0 failing member(s) across 0 production assembly/assemblies": an assembly with no executable member has no coverage rows, so the tool cannot name it. It becomes measurable when C2 (Stores), C7/C8 (Help) and C9/C10 (Conformance) put code in; each of those tasks must measure its library then.
- 2026-12-10: Doing -> Done. Eight projects scaffolded; baseline 84 assemblies at 100%/100%; coverage of each new library moves to the first task that gives it code
