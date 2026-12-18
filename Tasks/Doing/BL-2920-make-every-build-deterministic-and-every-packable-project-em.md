---
id: BL-2920
title: Make every build deterministic and every packable project emit a Source Link PDB and a .snupkg
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2919]
touches: [Directory.Build.props]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2920 — Make every build deterministic and every packable project emit a Source Link PDB and a .snupkg

## Goal

`dotnet pack Application/Surl.Api -c Release` writes a `.nupkg` and a `.snupkg` whose DLL's portable PDB carries Source Link metadata for the GitHub repository at the packed commit.

## Context

ADR-0229 decision 1 (BL-2919). Source Link for GitHub is part of the .NET SDK since .NET 8, so add no package reference. Edit `Directory.Build.props` only, in new, commented property groups: `Deterministic=true`; `ContinuousIntegrationBuild=true` when `$(GITHUB_ACTIONS)` is `true` (never locally, so local debugging keeps real paths); for non-test projects `DebugType=portable`, `DebugSymbols=true`, `PublishRepositoryUrl=true`, `EmbedUntrackedSources=true`; and for packable projects only (`IsPackable=true`, which test projects already turn off at line ~35) `IncludeSymbols=true` and `SymbolPackageFormat=snupkg`. Do not set `PublishAot` or `DebugType` for native output here; native symbols are BL-ids filed under ADR-0229 for `Surl.Console` and `Surl.Mcp`. `RepositoryUrl` is already in the three packable csproj files. Keep Release optimizations and the public API unchanged.

## Acceptance criteria

- [ ] `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-test -p:BundledProjectReferencesPrivateAssets=all -o <empty temp dir>` produces `Surly.Surl.Api.0.0.0-test.nupkg` and `Surly.Surl.Api.0.0.0-test.snupkg`.
- [ ] The `.nuspec` inside the `.nupkg` has a `<repository type="git" url="https://github.com/StewartScottRogers/Surl" commit="...">` element whose commit equals `git rev-parse HEAD`.
- [ ] `Surl.Api.pdb` inside the `.snupkg` holds a SourceLink custom debug information record (GUID CC110556-A091-4D38-9FEC-25AB9A351A6A) naming `raw.githubusercontent.com/StewartScottRogers/Surl/<commit>/*`, checked with a short PowerShell snippet over `System.Reflection.Metadata` (state the snippet in the Log).
- [ ] Packing twice from a clean tree at the same commit with `-p:ContinuousIntegrationBuild=true` gives byte-identical `Surl.Api.dll` (SHA-256 equal, both hashes in the Log).
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and no `.UnitTests` project gained a `.snupkg` or a packing property.
- [ ] `Directory.Build.props` still has no `PublishAot` and the `VerifyAotCompatibility` target is untouched.

## Notes

Shared file: `Directory.Build.props` is touched by few tasks; keep the diff to the new groups.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
