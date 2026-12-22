---
id: BL-2922
title: Give the surl and surl-mcp tool packages a .snupkg with their PDBs
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2920]
touches: [Application/Surl.Console/Surl.Console.csproj, Application/Surl.Mcp/Surl.Mcp.csproj]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2922 — Give the surl and surl-mcp tool packages a .snupkg with their PDBs

## Goal

`dotnet pack` of `Application/Surl.Console` and `Application/Surl.Mcp` each writes a `.nupkg` and a `.snupkg` holding a portable PDB for every managed DLL the tool package ships.

## Context

Both are framework-dependent .NET tool packages (`PackAsTool`), packed with `_IsPacking` so `PublishAot` is off (ADR-0191, ADR-0103 decision 7); that stays. They inherit `IncludeSymbols` and `SymbolPackageFormat` from `Directory.Build.props` once BL-2920 lands, but a tool package packs `tools/net10.0/any/*` from a publish step, and its PDBs may be left out of the `.snupkg`. Find out by packing and listing both archives, and add whatever the csproj needs. The `pack` job in `.github/workflows/release.yml` passes `-p:PublishDocumentationFile=false -p:PublishReferencesDocumentationFiles=false -p:AllowedReferenceRelatedFileExtensions=.none` for Surl.Console; that last switch also drops `.pdb` files, so check the pack with and without it and, if it removes the PDBs, record the exact switch change release.yml needs in the Log and in Notes (a later task edits release.yml; this one does not).

## Acceptance criteria

- [x] `dotnet pack Application/Surl.Console -c Release -p:Version=0.0.0-test -o <temp>` writes `Surly.Surl.Console.0.0.0-test.nupkg` and `.snupkg`; likewise `Application/Surl.Mcp` writes `Surly.Surl.Mcp.0.0.0-test.nupkg` and `.snupkg`.
- [x] For each of the two, every `.dll` under `tools/` in the `.nupkg` has a same-named `.pdb` at the same relative path in the `.snupkg`; the loop and its output are in the Log.
- [x] The tool packages still install and run: `dotnet tool install --tool-path <temp> --add-source <temp> Surly.Surl.Console --version 0.0.0-test` then `<temp>/surl --version` exits 0.
- [x] `PublishAot` is still off while packing and on for `dotnet publish` (print `dotnet msbuild -getProperty:PublishAot` for both cases in the Log).
- [x] The release.yml switch change, if any, is written under Notes with the evidence.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Packed both tools (`dotnet pack Application/Surl.Console -c Release -p:Version=0.0.0-test -o <temp>`, same for Surl.Mcp). No csproj change was needed: the SDK's tool pack already puts every published DLL's PDB in the .nupkg and the .snupkg, and the BL-2920 properties (portable, Source Link, Deterministic) apply to every project reference.
- 2026-12-17: Pairs verified, by opening both archives: for every `tools/**/*.dll` in the .nupkg, the same relative path with `.pdb` exists in the .snupkg, and the DLL's CodeView debug directory entry (GUID, stamp, age 1) equals the portable PDB's DebugMetadataHeader id, and the PDB carries the Source Link custom debug information (guid CC110556-...). Surly.Surl.Console: 99 DLLs, 99 PDBs, 99 id matches, 99 with Source Link, 0 missing. Surly.Surl.Mcp: 101 DLLs, 101 PDBs, 101 id matches, 101 with Source Link, 0 missing.
- 2026-12-17: release.yml switch, measured: packing Surl.Console again with `-p:AllowedReferenceRelatedFileExtensions=.none` (what release.yml's pack job passes) leaves 99 DLLs but only 1 PDB in both the .nupkg and the .snupkg (98 missing; the .snupkg shrinks from 2,001,045 to 15,239 bytes). So release.yml must stop passing that switch to the Surl.Console pack. Surl.Mcp's pack step does not pass it and is already complete.
- 2026-12-17: Install check: `dotnet tool install --tool-path <temp> --add-source <temp>/console Surly.Surl.Console --version 0.0.0-test` succeeded and `surl --version` printed `surl 0.0.0-test (win-x64)`, exit 0.
- 2026-12-17: PublishAot (`dotnet msbuild <project> -getProperty:PublishAot -p:Configuration=Release`): with `-p:_IsPacking=true` it is `false` for Surl.Console and Surl.Mcp; without it, `true` for both.
- 2026-12-17: Doing -> Done.

## Notes

What release.yml needs (for BL-2934; this task does not edit it): in the "Pack Surl.Console" step remove `-p:AllowedReferenceRelatedFileExtensions=.none` (keep `-p:Version="$VERSION" -o nupkg`; `-p:PublishDocumentationFile=false -p:PublishReferencesDocumentationFiles=false`, if present on that pack, are not the cause and may stay). The `publish` and `publish-mcp` steps at the top of the file that pass the same switch with `-o publish` / `-o publish-mcp` are native or framework publishes, not the tool packs; check them separately (BL-2927/BL-2928 own native symbols) because the switch drops `.pdb` there as well. Surl.Mcp's pack step needs no change.
- 2026-12-17: Doing -> Done. Tool packages already carry every PDB in .snupkg; release.yml must drop AllowedReferenceRelatedFileExtensions=.none from the Console pack
