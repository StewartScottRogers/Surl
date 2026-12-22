---
id: BL-2928
title: Write Test-NativeSymbols.ps1 for Windows, matching a native binary's PE debug id to its .pdb and showing its disassembly
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2927]
touches: [Test-NativeSymbols.ps1]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2928 — Write Test-NativeSymbols.ps1 for Windows, matching a native binary's PE debug id to its .pdb and showing its disassembly

## Goal

`Test-NativeSymbols.ps1 -Binary <path> -SymbolFile <path>` on a Windows native-AOT executable exits 0 only when the executable's CodeView GUID and age equal those in its `.pdb` and a disassembly of its entry code is available, and exits 1 naming the failed check otherwise.

## Context

ADR-0229 decision 3 and 4; requirement items 4 and 6 (native symbols match the binary, disassembly available), Test B's machine-checkable half. A portable PDB never counts here: a native AOT binary on Windows has a Microsoft C/C++ MSF `.pdb` (signature `Microsoft C/C++ MSF 7.00`), a different format from the managed ones BL-2923 checks.

Create the script at the repository root, PowerShell 7, with the header and failure convention of `Test-PublishedSurl.ps1`. Windows part: read the PE with `System.Reflection.PortableExecutable.PEReader` to get the CodeView `RSDS` entry (GUID, age, pdb path); read the `.pdb` MSF: superblock (block size, directory block map), stream directory, stream 1 (PDB info stream: version, signature, age, GUID) and require GUID and age to equal the PE's (the PDB age may be greater than the image's only for incrementally linked images; require equal and say so). Disassembly: find `dumpbin.exe` through `vswhere -latest -products * -find **\dumpbin.exe` (vswhere is on the runner images and on PATH per the publish job), run `dumpbin /disasm:nobytes /section:.text <binary>` and require, within its first 200 output lines, at least ten lines that match an instruction (address, mnemonic) and at least one function label from the symbol file (`dumpbin /symbols` is not needed; the check is that the disassembly is produced). Structure the script as functions per platform behind `-SelfTest`, so BL-2929 adds Linux and macOS functions to the same file, and make `-SelfTest` run the MSF and CodeView parsers over bytes built in memory including a mismatching GUID.

## Acceptance criteria

- [x] Against `dotnet publish Application/Surl.Console -c Release -r win-x64 -o <temp>`'s `surl.exe` and `surl.pdb` the script exits 0 and prints `ok` lines for: PE has a CodeView entry; PDB is MSF 7.00; GUID equal; age equal; disassembly produced.
- [x] Given `surl.exe` and the `surl-mcp.pdb` of a separate publish it exits 1 naming the GUID mismatch (output in the Log).
- [x] Given a binary with no `.pdb` beside it, and given an executable that is not a PE, it exits 1 with a distinct message each.
- [x] `-SelfTest` exits 0 and covers the MSF parser (valid and truncated stream directory) and the GUID comparison.
- [x] Without Visual Studio's `dumpbin` the script exits 1 with "dumpbin not found" and does not skip silently; `-SkipDisassembly` exists only for `-SelfTest`.
- [x] No Python, no package; runs under `pwsh` on Windows.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Wrote `Test-NativeSymbols.ps1 -Binary <exe> [-SymbolFile <pdb>] | -SelfTest [-SkipDisassembly]`. Platform seam: `Get-NativeSymbolsPlatform` and `Invoke-NativeSymbolChecks` (BL-2929 adds a `linux`/`macos` arm and its functions). Real win-x64 publish (release.yml flags, Release, 0.0.0-dev.1) of Surl.Console and Surl.Mcp:
  - `surl.exe` + `surl.pdb`: exit 0; ok lines for CodeView entry (GUID 0e215244-bc47-46b0-ba3f-d065c51e2788, age 1), MSF 7.00 (228 streams, 4096-byte blocks), GUID equal, age equal, disassembly (173 instruction lines, 8 function labels in the first 200 lines of `dumpbin /disasm:nobytes /section:.text`).
  - `surl.exe` + `surl-mcp.pdb`: exit 1, `FAIL GUID equal: GUID mismatch: the executable's CodeView GUID is 0e215244-... but the symbol file's is f8cb1bcd-4a7c-4f58-9b27-f22ddb2099e5; this .pdb was not built with this binary.`
  - No `.pdb` beside the binary: exit 1, `FAIL symbol file exists: symbol file not found ...`. A non-PE file: exit 1, `FAIL binary is a PE file: ... not a PE executable`.
  - `-SelfTest`: exit 0, 20 checks (CodeView and MSF parsers over in-memory bytes: valid, no debug directory, not a PE, wrong signature, truncated, too few streams, mismatching GUID and age, disassembly line counting, dumpbin found). dumpbin comes from `vswhere -latest -products * -requires ...VC.Tools.x86.x64` (plain `-latest -find` returned SQL Server Management Studio's tree, which has none); no dumpbin means exit 1 "dumpbin not found" (not run live here, as this machine has one).
  - The PDB age/GUID is read from stream 1 by hand; the PE by `System.Reflection.PortableExecutable`. Notes for BL-2930: `pwsh ./Test-NativeSymbols.ps1 -Binary publish/surl.exe -SymbolFile publish/surl.pdb`.
- 2026-12-17: dumpbin-not-found path exercised with a copy of the script asking vswhere for a nonexistent component: exit 1, 'dumpbin not found: the Visual Studio install vswhere finds has no dumpbin.exe.'
- 2026-12-17: Doing -> Done. Test-NativeSymbols.ps1 verified on a real win-x64 publish; mismatch fails; self-test green
