---
id: BL-2919
title: Decide how Surl keeps managed and native debugging and Native AOT consumption provable at every release (ADR-0229, NFR-021)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0229-managed-and-native-debugging-and-native-aot-consumption-gate-every-release.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2919 — Decide how Surl keeps managed and native debugging and Native AOT consumption provable at every release (ADR-0229, NFR-021)

## Goal

One ADR, ADR-0229, records how every Surl NuGet package and native binary keeps managed source debugging, native symbols and Native AOT consumption provable at release, and NFR-021 states the measurable rule.

## Context

Stewart's requirement (2026-12-17) asks for AOT compatibility, preserved source debugging, Native AOT publishing only where a binary is wanted, native debug symbols per platform, managed packages with .snupkg and Source Link, a Native AOT consumer app that references the generated package, two separate debugging validations (A managed, B native; neither substitutes for the other) and a release gate. Nothing in the repository mentions .snupkg, Source Link, `ContinuousIntegrationBuild`, `IncludeSymbols` or `SymbolPackageFormat` today.

What exists now (read before deciding): `Directory.Build.props` sets `IsAotCompatible=true` for every non-test project and its `VerifyAotCompatibility` target fails the build if one overrides it. `Application/Surl.Console` and `Application/Surl.Mcp` set `PublishAot=true` except while packing (`_IsPacking`). `Application/Surl.Api` is a library packed as `Surly.Surl.Api` with every referenced Surl assembly bundled into `lib/net10.0` (`BundleReferencedProjectAssemblies`). `.github/workflows/release.yml` publishes six RIDs (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64), packs the three packages in its `pack` job, and pushes only `.nupkg` files to nuget.org by trusted publishing (`dotnet nuget push "$id.$version.nupkg" ... --skip-duplicate`). Its `Package` steps archive only `surl`/`surl-mcp`, not the native symbol file, although `Test-PublishedSurl.ps1` allows `surl.pdb`, `surl.dbg` and `surl.dSYM` beside the binary. The repository is public.

Source Link for GitHub ships inside the .NET SDK since .NET 8 (dotnet/sourcelink README), so no package is added and Stewart's package rule is untouched; the ADR states this and cites https://github.com/dotnet/sourcelink and https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/sourcelink. Re-confirm it against the pinned SDK in `global.json` (10.0.401) by packing and reading the PDB; if it turns out a package is needed, stop and file a task assigned to Stewart instead.

Decisions the ADR must record, each with its reason:
1. The shared MSBuild properties for managed debugging (deterministic, `ContinuousIntegrationBuild` on CI only, `PublishRepositoryUrl`, `EmbedUntrackedSources`, portable PDBs, `IncludeSymbols` and `SymbolPackageFormat=snupkg` for packable projects only) and that `PublishAot` is never set in `Directory.Build.props` or on a library.
2. Where the consumer app lives and how it consumes the package: `Application/Surl.Api.AotConsumer/`, outside `Surl.slnx`, with its own empty `Directory.Build.props` and `Directory.Packages.props` so it inherits nothing, and a `nuget.config` naming a local feed folder that CI fills from the `pack` job. Say why a project reference would prove nothing, and that it is exempt from the one-`.UnitTests`-twin rule and from the coverage gate because it is a validation program, not a library.
3. Which checks run by machine in CI and which stay manual: PDB-to-DLL id matching, Source Link JSON with GitHub URLs at the tagged commit, .snupkg contents, `IsAotCompatible` assembly metadata, consumer publish with warnings as errors, the consumer running, native symbol identity (PE CodeView GUID and age against the PDB; ELF build-id against the `.dbg`; Mach-O UUID against the `.dSYM`), disassembly availability (`dumpbin /disasm`, `objdump -d`, `otool -tv`), and a batch debugger session where gdb, lldb or cdb is on the runner. Stepping and breakpoints in Visual Studio, VS Code or a native debugger are a manual walk-through, one per platform, recorded in a task assigned to Stewart.
4. Native symbols are released: each `surl` and `surl-mcp` archive gets a matching symbol archive for the same RID, listed in SHA256SUMS and attached to the GitHub release; symbols are never stripped without that separate artifact.
5. The release gate: the `release` job `needs` every job that runs these checks, so one failure blocks both the GitHub release and the nuget.org push.
6. Native AOT limitations to document: reflection-based serialization, dynamic loading, per-platform symbol formats, that a portable PDB covers managed code only, and that Surl.Api's package is managed and is published native by its consumer.

Add NFR-021 to the table in `Documentation/Product/Requirements.md` after NFR-020 in the same column style: the rule, the threshold (0 AOT or trim warnings, 0 mismatched symbol ids) and "Enforced by" naming the scripts and release.yml jobs the later tasks build, as "Draft until BL-ids ... land" in the form earlier Draft rows use (read NFR-019's row for the wording).

## Acceptance criteria

- [x] `Documentation/Planning/Decisions/ADR-0229-managed-and-native-debugging-and-native-aot-consumption-gate-every-release.md` exists, marked "Decided by Claude under Stewart's delegation", with the six decisions above, each with its reason.
- [x] The ADR states that Source Link ships in the SDK (with the two URLs) and that no package is added, and cites no use of the Curl port.
- [x] The ADR names the files the later tasks create (the scripts, the consumer folder, the release.yml jobs) by their exact paths, as listed on this board's tasks filed with it.
- [x] `Documentation/Planning/Decisions/README.md` lists ADR-0229 in its index in the existing format.
- [x] `Documentation/Product/Requirements.md` has an NFR-021 row after NFR-020 stating the rule, its threshold and its enforcement, marked Draft.
- [x] `dotnet build -warnaserror` of the solution is clean (docs only; nothing else changes).

## Notes

Later tasks depend on this one. The ADR's file list is the contract between them; if a task on the board names a different path, the board wins and the ADR is amended in the same change.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: ADR-0229 and NFR-021 (Draft) written. Source Link verified in the SDK (10.0.405 satisfies the 10.0.401 pin) by a scratch pack: no package needed, no question for Stewart. Added a Notes line to BL-2925 (the AotConsumer exemption). Unverified here: dotnet nuget push of .snupkg (BL-2934), ILLink warning switches (BL-2926).
- 2026-12-17: Doing -> Done. ADR-0229 and NFR-021 (Draft) record how managed and native debugging and Native AOT consumption gate every release
