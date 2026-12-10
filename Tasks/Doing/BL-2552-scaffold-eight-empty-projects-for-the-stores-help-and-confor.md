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
completed:
---
# BL-2552 — Scaffold eight empty projects for the Stores, Help and Conformance splits

## Goal

All eight new projects exist, empty, in `Surl.slnx` in ordinal order, with Stores registered as a composition root and the Conformance exemption extended.

## Context

Plan C1 (section 3). Projects: `Application/Surl.Composition.Stores.UnitLibrary` and `.UnitTests`, `Application/Surl.Cli.Help.UnitLibrary` and `.UnitTests`, `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary` and `.UnitTests`, `Conformance/Surl.Conformance.CurlPort.UnitLibrary` and `.UnitTests`. Created with `new-project`. Ordinal order stays correct: Surl.Cli.Help.* sorts before Surl.Cli.UnitLibrary; Surl.Composition.Stores.* before Surl.Composition.UnitLibrary; Surl.Conformance.UnitLibrary, then UnitTests, then UpstreamTestCases.*. Add Stores to `CompositionRoots` in `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs` (line 60) and extend the Conformance exemption in `EveryProjectOutsideTheHostsAndConformance_ReferencesNoCompositionRoot` to recognise the new names (S3). This is the only task that edits Surl.slnx, so later moves run in parallel. Leftover worktrees break ProtocolIsolationTests, so none may be left (plan risks). Depends on the ADR task BL-2551.

## Acceptance criteria

- [ ] The eight projects exist, each with a CLAUDE.md if sibling projects have one, and are in `Surl.slnx` in the right solution folder in ordinal order.
- [ ] Whole `dotnet build -warnaserror` is clean, including `VerifyAotCompatibility`.
- [ ] `ProtocolIsolationTests` pass with Stores in `CompositionRoots` and the Conformance exemption covering the new names.
- [ ] Each new test project has one placeholder test that passes.
- [ ] `Measure-CodeQuality.ps1 -Library` on each of the four new libraries (full assembly names) reports 100% line and branch coverage.

## Notes

No freeze is needed: the new projects are empty. Only task that edits Surl.slnx.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
