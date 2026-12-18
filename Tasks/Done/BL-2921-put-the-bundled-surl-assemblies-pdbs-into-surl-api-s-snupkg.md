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
completed: 2026-12-17
---
# BL-2921 — Put the bundled Surl assemblies' PDBs into Surl.Api's .snupkg

## Goal

Every assembly that `Surly.Surl.Api` bundles into `lib/net10.0` has its portable PDB in the matching `.snupkg`, so a consumer steps into any Surl source file, not only `Surl.Api`'s own.

## Context

`Surl.Api.csproj` bundles each referenced project's DLL through `BundleReferencedProjectAssemblies` (a `BuildOutputInPackage` item), and the SDK's symbol package takes only the project's own PDB. Add the PDBs through the SDK's `TargetsForTfmSpecificDebugSymbolsInPackage` hook (or `TargetsForTfmSpecificBuildOutput` with `.pdb` items, whichever packs into the `.snupkg` and not the `.nupkg`; confirm by listing both archives). The PDBs sit next to each referenced DLL in its `bin` output. Edit `Application/Surl.Api/Surl.Api.csproj` only. Pack as in BL-2920: `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-test -p:BundledProjectReferencesPrivateAssets=all -o <empty temp dir>`.

## Acceptance criteria

- [x] For each DLL under `lib/net10.0/` in the `.nupkg`, the `.snupkg` holds a `.pdb` of the same base name in the same folder (a PowerShell loop over both archives with `System.IO.Compression`; its output in the Log).
- [x] The `.nupkg` holds no `.pdb`.
- [x] Each PDB's id (the `DebugDirectory` CodeView entry of its DLL, read with `System.Reflection.Metadata`) equals the id in the PDB's own header for every pair, shown for three pairs including `Surl.Core.UnitLibrary`.
- [x] `dotnet build Application/Surl.Api -warnaserror` and the fast tests of `Surl.Api.UnitTests` pass.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Added the `BundleReferencedProjectSymbols` target to `Surl.Api.csproj` (hooked through `TargetsForTfmSpecificDebugSymbolsInPackage`; each item carries `FinalOutputPath`, `TargetPath` and `TargetFramework`). Packed with `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-test -p:BundledProjectReferencesPrivateAssets=all`: the `.nupkg` holds 0 `.pdb` files; every one of its 98 `lib/net10.0/*.dll` has a same-named `.pdb` in the `.snupkg`; for all 98 pairs the PDB header id (GUID and stamp) equals the DLL's CodeView debug-directory entry and the PDB has the Source Link custom debug information. Shown: Surl.Api 2f4bffc0-e20f-4f0a-8c2f-ba5c99432b16, Surl.Core.UnitLibrary 0e734982-6aba-45f2-9740-276e37704778, Surl.Networking.UnitLibrary 5e8c270c-e344-4d81-aef4-65cd99ed51fb, each idmatch=True sourcelink=True.
- 2026-12-17: Doing -> Done. Bundled assemblies' PDBs packed into the snupkg; 98 pairs verified
