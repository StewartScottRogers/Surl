---
id: BL-2923
title: Write Test-NuGetSymbolPackages.ps1, which checks each package's .snupkg against its DLLs
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2921, BL-2922]
touches: [Test-NuGetSymbolPackages.ps1]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2923 — Write Test-NuGetSymbolPackages.ps1, which checks each package's .snupkg against its DLLs

## Goal

`Test-NuGetSymbolPackages.ps1 -PackageDirectory <dir> -Version <v>` exits 0 only when each of the three Surl packages has a `.snupkg` whose PDBs match its DLLs, and names the first mismatch and exits 1 otherwise.

## Context

Managed validation, ADR-0229 decision 3 (Test A's machine-checkable half). PowerShell 7 only, at the repository root beside `Test-PublishedSurl.ps1` (copy its header style and its failure convention: fail on the first failed check, name it, exit 1). Use `System.IO.Compression.ZipFile` and `System.Reflection.Metadata` / `System.Reflection.PortableExecutable` (both in the runtime, no package) to read each `.dll`'s CodeView debug directory entry (PDB GUID, age, embedded path) and the portable PDB's own id in the `.snupkg`. Packages: `Surly.Surl.Api` (DLLs under `lib/net10.0/`), `Surly.Surl.Console` and `Surly.Surl.Mcp` (DLLs under `tools/`). Surl DLLs are those named `Surl.*.dll`, `surl.dll` or `surl-mcp.dll`. Expose the checks as functions and give the script a `-SelfTest` switch that runs them over fixture data built in memory (no network, no pack), so the negative cases are proven without a pack.

## Acceptance criteria

- [ ] Against the output of packing the three packages (BL-2920, BL-2921, BL-2922 recipes, version `0.0.0-test`), `Test-NuGetSymbolPackages.ps1` exits 0 and prints one `ok` line per check.
- [ ] Checks, each named in its failure message: each package has a `.snupkg` of the same id and version; every Surl DLL has a PDB in it at the same relative path; the PDB id equals the DLL's CodeView GUID and age stamp; the `.nupkg` holds no `.pdb`; no PDB is `windows` format (a portable PDB starts with the `BSJB` signature).
- [ ] A copy of the packages with one PDB replaced by another's makes it exit 1 and name the DLL (the command and output are in the Log), and `-SelfTest` runs the same negative cases without a pack and exits 0.
- [ ] A missing `.snupkg` and a missing PDB each exit 1 with their own message.
- [ ] No Python, no package, no network access; the script runs on Windows, Linux and macOS PowerShell 7.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
