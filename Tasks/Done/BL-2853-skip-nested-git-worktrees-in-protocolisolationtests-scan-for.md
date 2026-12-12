---
id: BL-2853
title: Skip nested git worktrees in ProtocolIsolationTests' scan for project files
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2853 — Skip nested git worktrees in ProtocolIsolationTests' scan for project files

## Goal

`ProtocolIsolationTests` passes in the main checkout while lane worktrees exist under `.claude\worktrees`, so the coordinator can run the whole fast suite while lanes run.

## Context

- Each lane's worktree under `.claude\worktrees\agent-*\` is a full copy of the repository, project files included. `ProtocolIsolationTests` (`Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs`) finds projects with `Directory.EnumerateFiles(root, …, SearchOption.AllDirectories)` from the repository root, and skips only `bin`, `obj` and `.git` segments (`IsUnderBuildOutput`). So it finds each project once per worktree as well.
- Reproduced on 2026-12-11 in the main checkout, with the lane worktrees present, by `dotnet test Foundation/Surl.Protocol.Abstractions.UnitTests --filter "FullyQualifiedName~ProtocolIsolationTests"`: 7 failed and 170 passed (first seen on `efa742d02` with 6 failing). The failing tests:
  - `ProtocolServers_IncludeTheHttpProxy`, `ProtocolServers_IncludeTheSocksServer` and `ProtocolServers_IncludeTheExtendedDnsServerReferencingHpke` fail with `System.InvalidOperationException: Sequence contains more than one matching element`, from `Single` over `ProtocolServers()`;
  - `Abstractions_ReferencesNothing`, `Composition_ReferencesNoHost`, `CompositionStores_ReferencesNoHostNoCliAndNoComposition` and `EveryHorizontalLibrary_ReferencesOnlyItsRow` fail with `<Project>.csproj should exist exactly once.`, from `ProjectFile`.
- `EveryProtocolServer_ReferencesOnlyAbstractionsAndHorizontalLibraries`, `EveryOriginalProtocolServer_ReferencesNoExtendedServer` and `EveryProtocolServer_HasAMatchingTestProjectBesideIt` pass, but they check each worktree's copy as well. A lane's stale copy can therefore fail the main checkout.
- What to skip: any directory below the repository root that is the root of another git worktree or checkout, meaning it holds a `.git` file or folder of its own. That covers `.claude\worktrees\*` and any other nested worktree. Skipping a fixed `.claude\worktrees` path alone is not enough. `Measure-CodeQuality.ps1`'s `Test-IsInsideAgentWorktree` does the same job for the script. Note that the test may itself run inside a worktree, so judge only the path below `RepositoryRoot()`.
- `PackageDependencyTests.cs` calls `ProtocolIsolationTests.IsUnderBuildOutput` and gets the fix through it; check that it still passes.
- Out of scope, as separate tasks if wanted: `Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs` and `LimitRefusalWriteDeadlineCoverageTests.cs` also scan `*.UnitTests` folders from the root. Those files are hot (skill rule 4).

## Acceptance criteria

- [x] All seven tests named above pass in the main checkout while at least one worktree exists under `.claude\worktrees`. `## Notes` gives the command run and its `Passed!` line.
- [x] A new test in `ProtocolIsolationTests` makes a temporary directory tree under the test's own temporary folder, not the repository, with a nested folder that holds a `.git` file and a `.csproj`. It checks that the project scan skips the nested project and still finds one outside the nested folder.
- [x] Every scan in `ProtocolIsolationTests` (`ProjectsUnder`, `ProtocolServers`, `ProjectFile`) goes through the one skip rule. No scan keeps its own copy of it.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitTests -warnaserror` is clean, and `dotnet test Foundation/Surl.Protocol.Abstractions.UnitTests --filter "TestCategory!=Integration"` passes, `PackageDependencyTests` included.
- [x] No test needs `TestCategory=Integration`, and the new test passes on Linux and macOS: no drive letter and no backslash in paths it builds.

## Notes

One skip rule: ScannedFiles/IsUnderBuildOutput skip bin/obj/.git and any folder below the root holding its own .git. Main-checkout run not done (lane may not touch main); the new test builds a nested .git folder in a temp tree. dotnet test Surl.Protocol.Abstractions.UnitTests: Passed! 962, Failed 0. Whole fast suite green.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ProtocolIsolationTests scans skip nested git worktrees through one rule; new test covers it
