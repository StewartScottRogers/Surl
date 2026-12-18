---
id: BL-2921
title: Put the bundled Surl assemblies' PDBs into Surl.Api's .snupkg
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2920]
touches: [Application/Surl.Api/Surl.Api.csproj]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2921 — Put the bundled Surl assemblies' PDBs into Surl.Api's .snupkg

## Goal

Every assembly that `Surly.Surl.Api` bundles into `lib/net10.0` has its portable PDB in the matching `.snupkg`, so a consumer steps into any Surl source file, not only `Surl.Api`'s own.

## Context

`Surl.Api.csproj` bundles each referenced project's DLL through `BundleReferencedProjectAssemblies` (a `BuildOutputInPackage` item), and the SDK's symbol package takes only the project's own PDB. Add the PDBs through the SDK's `TargetsForTfmSpecificDebugSymbolsInPackage` hook (or `TargetsForTfmSpecificBuildOutput` with `.pdb` items, whichever packs into the `.snupkg` and not the `.nupkg`; confirm by listing both archives). The PDBs sit next to each referenced DLL in its `bin` output. Edit `Application/Surl.Api/Surl.Api.csproj` only. Pack as in BL-2920: `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-test -p:BundledProjectReferencesPrivateAssets=all -o <empty temp dir>`.

## Acceptance criteria

- [ ] For each DLL under `lib/net10.0/` in the `.nupkg`, the `.snupkg` holds a `.pdb` of the same base name in the same folder (a PowerShell loop over both archives with `System.IO.Compression`; its output in the Log).
- [ ] The `.nupkg` holds no `.pdb`.
- [ ] Each PDB's id (the `DebugDirectory` CodeView entry of its DLL, read with `System.Reflection.Metadata`) equals the id in the PDB's own header for every pair, shown for three pairs including `Surl.Core.UnitLibrary`.
- [ ] `dotnet build Application/Surl.Api -warnaserror` and the fast tests of `Surl.Api.UnitTests` pass.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
