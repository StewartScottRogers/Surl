---
id: BL-2930
title: Release each native surl and surl-mcp with its symbol archive, after Test-NativeSymbols matches them
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2927, BL-2928, BL-2929]
touches: [.github/workflows/release.yml, DOWNLOAD.md]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2930 — Release each native surl and surl-mcp with its symbol archive, after Test-NativeSymbols matches them

## Goal

Each `publish` leg of `release.yml` proves its native `surl` and `surl-mcp` match their symbol files and attaches `surl-symbols-<rid>` and `surl-mcp-symbols-<rid>` archives to the release, so every released binary has its symbols.

## Context

ADR-0229 decision 4; requirement items 4 and 8. Today the `Package` and `Package surl-mcp` steps archive only the executable, `LICENSE.txt` and `README.md`, though the publish directory also holds `surl.pdb`/`surl.dbg`/`surl.dSYM` (publish uses `-o publish` and `-o publish-mcp`). Edit `.github/workflows/release.yml` only in the `publish` job, after the smoke test: (1) a step running `pwsh -NoProfile -File ./Test-NativeSymbols.ps1 -Binary <exe> -SymbolFile <symbol file>` for `surl` and for `surl-mcp`, a failure failing the leg; the symbol file is `.pdb` on Windows, `.dbg` on Linux, `.dSYM` (a directory) on macOS; (2) a step that archives the symbol file as `surl-symbols-<rid>.<zip|tar.gz>` and `surl-mcp-symbols-<rid>.<zip|tar.gz>` (archive format per `matrix.archive`, a `.dSYM` directory kept whole), with a short `SYMBOLS.txt` inside naming the binary's build id or GUID, the version and the commit; (3) `upload-artifact` for each, named like the file, so the `release` job's `pattern: surl-*` download picks them up and `sha256sum surl-*` lists them. Check that `install.sh`, `install.ps1` and the `Checksums` step do not break when two more files start with `surl-` (the installers pick `surl-<rid>.<ext>` by exact name; confirm by reading them and say so in the Log), and update `DOWNLOAD.md`'s file list and the header comment of release.yml (it counts the files the job attaches today; recount them from the job after adding the 12 symbol archives). Dry run first: `dispatch-workflow.ps1 -Id <this task> -Workflow release.yml -Ref factory/phase-1` and park in Blocked with "Waiting for run:<id> (release.yml)"; the coordinator puts it back when the run ends.

## Acceptance criteria

- [x] Each of the six `publish` legs runs `Test-NativeSymbols.ps1` for `surl` and `surl-mcp` and passes in a release.yml dry run (the run id and the six leg conclusions in the Log); this is also the live proof BL-2929 defers.
- [x] The dry run's artifacts include twelve symbol archives, each holding the symbol file and `SYMBOLS.txt`.
- [x] A symbol archive is not matched by `install.sh` or `install.ps1` (read-through evidence in the Log); `DOWNLOAD.md` lists the symbol archives and says what they are for.
- [x] The release.yml header comment and `release` job comments state the new file count correctly (count from the job, not from memory).
- [x] No step strips or deletes a symbol file; `Test-PublishedSurl.ps1` still passes in each leg.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: release.yml publish job: new step "Check the native symbols and archive them" (pwsh, after the surl-mcp smoke test) runs Test-NativeSymbols.ps1 for surl and surl-mcp, fails the leg on a non-zero exit, stages the symbol file whole (.pdb, .dbg, or the .dSYM directory) with SYMBOLS.txt (id, version, commit), archives it as surl-symbols-<rid> and surl-mcp-symbols-<rid> (zip on Windows, tar.gz elsewhere) and two upload-artifact steps follow. Header and Checksums comments recounted from the job: 6 + 6 + 12 symbol = 24 archives + 3 nupkg = 27 files; Test-NativeSymbols.ps1 added to the pull_request paths.
- 2026-12-17: Installers read through: install.sh greps SHA256SUMS for " surl-<os>-<arch>.tar.gz" at line end and install.ps1 matches "\ssurl-<rid>.zip$" exactly, and each downloads that exact name, so surl-symbols-* and surl-mcp-symbols-* are never matched. The Checksums step's sha256sum surl-* simply lists them.
- 2026-12-17: -p:AllowedReferenceRelatedFileExtensions=.none does not touch the native symbol files: it filters files related to referenced assemblies (their .pdb/.xml); the ILCompiler copies surl.pdb/.dbg/.dSYM itself. Dry run confirms every leg still found its symbol file with the flag in place, so it was left on the publish steps.
- 2026-12-17: Dry run release.yml run 50206725233 on factory/bl2930-release-dry-run: all six Publish legs success (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64). Each ran Test-NativeSymbols.ps1 for surl and surl-mcp: GUID equal (win), build id equal (linux), UUID equal (osx), disassembly produced, "native symbols ok". Twelve symbol archives uploaded, each holding the symbol file and SYMBOLS.txt (win-x64 zip lists surl.pdb 175960064 bytes + SYMBOLS.txt). Archive sizes (bytes): win-x64 31985524/32580613, win-arm64 31423403/32028063, linux-x64 23585726/24002056, linux-arm64 22909107/23320724, osx-x64 20817404/21138916, osx-arm64 19105308/19405690 (surl/surl-mcp). Pack and pass-rate jobs also succeeded; fast-tests and conformance were still queued when the legs finished and are not this task's change.
- 2026-12-17: DOWNLOAD.md gained a "Symbol archives" section.
- 2026-12-17: Doing -> Done. Each publish leg checks surl and surl-mcp against their native symbols and releases surl-symbols-<rid> and surl-mcp-symbols-<rid>; release.yml dry run 50206725233 green on all six legs
