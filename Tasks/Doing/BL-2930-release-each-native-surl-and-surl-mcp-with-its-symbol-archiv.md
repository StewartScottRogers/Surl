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
completed:
---
# BL-2930 — Release each native surl and surl-mcp with its symbol archive, after Test-NativeSymbols matches them

## Goal

Each `publish` leg of `release.yml` proves its native `surl` and `surl-mcp` match their symbol files and attaches `surl-symbols-<rid>` and `surl-mcp-symbols-<rid>` archives to the release, so every released binary has its symbols.

## Context

ADR-0229 decision 4; requirement items 4 and 8. Today the `Package` and `Package surl-mcp` steps archive only the executable, `LICENSE.txt` and `README.md`, though the publish directory also holds `surl.pdb`/`surl.dbg`/`surl.dSYM` (publish uses `-o publish` and `-o publish-mcp`). Edit `.github/workflows/release.yml` only in the `publish` job, after the smoke test: (1) a step running `pwsh -NoProfile -File ./Test-NativeSymbols.ps1 -Binary <exe> -SymbolFile <symbol file>` for `surl` and for `surl-mcp`, a failure failing the leg; the symbol file is `.pdb` on Windows, `.dbg` on Linux, `.dSYM` (a directory) on macOS; (2) a step that archives the symbol file as `surl-symbols-<rid>.<zip|tar.gz>` and `surl-mcp-symbols-<rid>.<zip|tar.gz>` (archive format per `matrix.archive`, a `.dSYM` directory kept whole), with a short `SYMBOLS.txt` inside naming the binary's build id or GUID, the version and the commit; (3) `upload-artifact` for each, named like the file, so the `release` job's `pattern: surl-*` download picks them up and `sha256sum surl-*` lists them. Check that `install.sh`, `install.ps1` and the `Checksums` step do not break when two more files start with `surl-` (the installers pick `surl-<rid>.<ext>` by exact name; confirm by reading them and say so in the Log), and update `DOWNLOAD.md`'s file list and the header comment of release.yml (it counts the files the job attaches today; recount them from the job after adding the 12 symbol archives). Dry run first: `dispatch-workflow.ps1 -Id <this task> -Workflow release.yml -Ref factory/phase-1` and park in Blocked with "Waiting for run:<id> (release.yml)"; the coordinator puts it back when the run ends.

## Acceptance criteria

- [ ] Each of the six `publish` legs runs `Test-NativeSymbols.ps1` for `surl` and `surl-mcp` and passes in a release.yml dry run (the run id and the six leg conclusions in the Log); this is also the live proof BL-2929 defers.
- [ ] The dry run's artifacts include twelve symbol archives, each holding the symbol file and `SYMBOLS.txt`.
- [ ] A symbol archive is not matched by `install.sh` or `install.ps1` (read-through evidence in the Log); `DOWNLOAD.md` lists the symbol archives and says what they are for.
- [ ] The release.yml header comment and `release` job comments state the new file count correctly (count from the job, not from memory).
- [ ] No step strips or deletes a symbol file; `Test-PublishedSurl.ps1` still passes in each leg.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
