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
completed:
---
# BL-2922 — Give the surl and surl-mcp tool packages a .snupkg with their PDBs

## Goal

`dotnet pack` of `Application/Surl.Console` and `Application/Surl.Mcp` each writes a `.nupkg` and a `.snupkg` holding a portable PDB for every managed DLL the tool package ships.

## Context

Both are framework-dependent .NET tool packages (`PackAsTool`), packed with `_IsPacking` so `PublishAot` is off (ADR-0191, ADR-0103 decision 7); that stays. They inherit `IncludeSymbols` and `SymbolPackageFormat` from `Directory.Build.props` once BL-2920 lands, but a tool package packs `tools/net10.0/any/*` from a publish step, and its PDBs may be left out of the `.snupkg`. Find out by packing and listing both archives, and add whatever the csproj needs. The `pack` job in `.github/workflows/release.yml` passes `-p:PublishDocumentationFile=false -p:PublishReferencesDocumentationFiles=false -p:AllowedReferenceRelatedFileExtensions=.none` for Surl.Console; that last switch also drops `.pdb` files, so check the pack with and without it and, if it removes the PDBs, record the exact switch change release.yml needs in the Log and in Notes (a later task edits release.yml; this one does not).

## Acceptance criteria

- [ ] `dotnet pack Application/Surl.Console -c Release -p:Version=0.0.0-test -o <temp>` writes `Surly.Surl.Console.0.0.0-test.nupkg` and `.snupkg`; likewise `Application/Surl.Mcp` writes `Surly.Surl.Mcp.0.0.0-test.nupkg` and `.snupkg`.
- [ ] For each of the two, every `.dll` under `tools/` in the `.nupkg` has a same-named `.pdb` at the same relative path in the `.snupkg`; the loop and its output are in the Log.
- [ ] The tool packages still install and run: `dotnet tool install --tool-path <temp> --add-source <temp> Surly.Surl.Console --version 0.0.0-test` then `<temp>/surl --version` exits 0.
- [ ] `PublishAot` is still off while packing and on for `dotnet publish` (print `dotnet msbuild -getProperty:PublishAot` for both cases in the Log).
- [ ] The release.yml switch change, if any, is written under Notes with the evidence.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
