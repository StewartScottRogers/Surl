---
id: BL-2925
title: Add AotPolicyTests, which fail on PublishAot in a library and on runtime code generation or unbounded loading in production code
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2919]
touches: [Foundation/Surl.Protocol.Abstractions.UnitTests/AotPolicyTests.cs]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2925 — Add AotPolicyTests, which fail on PublishAot in a library and on runtime code generation or unbounded loading in production code

## Goal

A new `AotPolicyTests` class fails the fast tests when a production project turns on `PublishAot` or overrides `IsAotCompatible`, or when production source uses runtime code generation, dynamic assembly loading, or unannotated reflection.

## Context

ADR-0229 and requirement items 1 and 3. `Foundation/Surl.Protocol.Abstractions.UnitTests` already holds repository-wide scans (`PackageDependencyTests`, `PeerDisclosureSourceScanTests`); copy how `PeerDisclosureSourceScanTests` finds the repository root and enumerates files, and add one new file, `AotPolicyTests.cs`, there. Scan every non-`.UnitTests` `*.csproj` and `*.cs` under `Application`, `Foundation`, `Protocols`, `Cryptography` and `Conformance` (skip `bin`, `obj`, `.claude/worktrees`, and the test projects).

Project rules: only `Application/Surl.Console` and `Application/Surl.Mcp` may mention `PublishAot`; no csproj mentions `IsAotCompatible` set to anything but `true`; `Directory.Build.props` has `PublishAot` nowhere.

Source rules (strip comments and string literals before matching, as the peer-disclosure scan does): none of `System.Reflection.Emit`, `DynamicMethod`, `AssemblyBuilder`, `Expression.Lambda(...).Compile`, `CSharpScript`, `Assembly.Load(`, `Assembly.LoadFrom(`, `Assembly.LoadFile(`, `AssemblyLoadContext`, `MakeGenericType(`, `MakeGenericMethod(`, `Type.GetType(`, non-generic `Activator.CreateInstance(`, `RuntimeHelpers.RunClassConstructor`; no `[UnconditionalSuppressMessage]`, `#pragma warning disable IL2` or `IL3`; no `JsonSerializer.Serialize` or `Deserialize` call without a `JsonTypeInfo` or a source-generated context argument; no `[RequiresUnreferencedCode]` or `[RequiresDynamicCode]` on a public member. A hit that is correct (for example `JsonElement.GetProperty` is not reflection) is excluded by making the pattern precise, never by a loose skip; a true hit that cannot be fixed within this task goes into a named `KnownHits` list (file, line text, reason, the follow-up task ID) and the follow-up is filed with `task-board.ps1 new`.

Run the scan first and report the hit count in the Log. Fix hits in production code only when each fix is a few lines; otherwise list and file.

## Acceptance criteria

- [x] `AotPolicyTests.cs` has one test per rule above (project rules and each source rule family), each with a planted-violation case over an in-memory string proving the pattern fires, and a pass case over the real tree.
- [x] `dotnet test Foundation/Surl.Protocol.Abstractions.UnitTests --filter "FullyQualifiedName~AotPolicyTests"` passes.
- [x] The Log states the number of real hits found, how many were fixed, how many sit in `KnownHits`, and each remaining one has a filed follow-up task ID (or the list is empty).
- [x] The test file has no `[TestCategory("Integration")]`, uses only forward slashes in expected paths, and passes on Linux and macOS (no drive letters, no Windows-only text).
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitTests -warnaserror` is clean.

## Notes

- BL-2919 (ADR-0229 decision 2): `Application/Surl.Api.AotConsumer/` (BL-2931) sets `PublishAot=true` and is a third project under `Application` outside `Surl.slnx`, so the criterion "only `Surl.Console` and `Surl.Mcp` may mention `PublishAot`" needs that folder excluded by name, and the project rules must skip its csproj (it is a validation program, not a production library). Decide at build time whether the ordering of BL-2931 requires the exclusion to be added in whichever of the two tasks lands second.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Added AotPolicyTests.cs (project rules: PublishAot only in Surl.Console and Surl.Mcp, IsAotCompatible never set to anything but true, Directory.Build.props names no PublishAot; six source-rule families, each with planted-violation cases and a pass case over the real tree; Application/Surl.Api.AotConsumer excluded by name in the file enumeration, per BL-2919). Scan result before and after: 0 real hits found, 0 fixed, 0 in KnownHits, no follow-up tasks needed. Filtered run: 42 passed; build -warnaserror clean.
- 2026-12-17: Doing -> Done. AotPolicyTests added: project rules and six source-rule families, 0 real hits
