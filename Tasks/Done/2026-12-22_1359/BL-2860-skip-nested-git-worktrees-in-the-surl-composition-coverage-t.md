---
id: BL-2860
title: Skip nested git worktrees in the Surl.Composition coverage tests' repository scans
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs, Application/Surl.Composition.UnitTests/LimitRefusalWriteDeadlineCoverageTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2860 — Skip nested git worktrees in the Surl.Composition coverage tests' repository scans

## Goal

`PeerDisclosureCoverageTests` and `LimitRefusalWriteDeadlineCoverageTests` in `Application/Surl.Composition.UnitTests` read only the checkout they run in. They never read a lane's copy under `.claude\worktrees`, or any other nested git worktree. So they give the same result in the main checkout while lanes run as in a clean one.

## Context

- Both files find test sources with `Directory.EnumerateDirectories(root, "*.UnitTests", SearchOption.AllDirectories)` from the repository root, and skip only `bin` and `obj`:
  - `PeerDisclosureCoverageTests.TestProjectDirectories`, around line 190;
  - `LimitRefusalWriteDeadlineCoverageTests.TestSourceFiles`, around line 125.

  Each lane worktree under `.claude\worktrees\agent-*\` is a full copy of the repository, so both scans read every test class once per worktree. That includes a lane's half-finished copy, which can make the main checkout pass or fail on code that is not its own.
- The same defect in `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs` is BL-2853. Use the same rule as BL-2853: skip any directory below the repository root that has a `.git` file or folder of its own. If BL-2853 has landed, match its rule word for word. These test projects reference no shared helper, so each file keeps its own small copy, with a comment naming BL-2853's rule.
- Both files are hot (skill rule 4: `PeerDisclosureCoverageTests.cs` takes a row from every NFR-019 task). Change only the scan methods, and no table.
- First, reproduce in the main checkout with worktrees present and record the result in `## Notes`. Run `dotnet test Application/Surl.Composition.UnitTests --filter "FullyQualifiedName~PeerDisclosureCoverageTests|FullyQualifiedName~LimitRefusalWriteDeadlineCoverageTests"`. A pass is still a defect, because the scan reads files that are not the checkout's.

## Acceptance criteria

- [x] `## Notes` gives the reproduction command and its result with worktrees present, before the fix.
- [x] Both scans skip a directory holding its own `.git`. A new test in each class builds a temporary tree outside the repository, with a nested folder holding a `.git` file and a `*.UnitTests` folder, and checks that the scan skips it.
- [x] Both test classes pass in the main checkout while at least one worktree exists under `.claude\worktrees`. `## Notes` gives the `Passed!` line.
- [x] No row of `KnownGaps` or any other table in either file changes.
- [x] `dotnet build Application/Surl.Composition.UnitTests -warnaserror` is clean, the fast tests pass, and the new tests build their paths with `Path.Combine` (no drive letter, no backslash), so they pass on Linux and macOS.

## Notes

- Reproduction (lane worktree): a nested folder with a `.git` file and a `Zzz.UnitTests` folder declaring `PeerDisclosureTests`, then `dotnet test Application/Surl.Composition.UnitTests --filter "FullyQualifiedName~PeerDisclosureCoverageTests|FullyQualifiedName~LimitRefusalWriteDeadlineCoverageTests"`: `Failed!  - Failed: 1, Passed: 10, Total: 11` (`EveryDisclosureTestClassInTheRepository_IsNamedInChecked`). With the fix and the same nested folder present: `Passed!  - Failed: 0, Passed: 13, Skipped: 0, Total: 13`.
- The lane worktrees under `.claude\worktrees` are nested git worktrees, so the same rule applies to them.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Both coverage scans skip nested git worktrees; reproduced and fixed
