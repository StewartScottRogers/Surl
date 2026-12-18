---
id: BL-2929
title: Extend Test-NativeSymbols.ps1 to Linux and macOS: ELF build id against .dbg, Mach-O UUID against .dSYM, disassembly
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2928]
touches: [Test-NativeSymbols.ps1]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2929 — Extend Test-NativeSymbols.ps1 to Linux and macOS: ELF build id against .dbg, Mach-O UUID against .dSYM, disassembly

## Goal

`Test-NativeSymbols.ps1` on Linux checks the ELF build id of `surl` against its `.dbg`, and on macOS the Mach-O UUID against its `.dSYM`, and on each shows that machine-code disassembly is available.

## Context

ADR-0229 decision 3; requirement items 4 and 6. Add Linux and macOS functions to the script BL-2928 created, using only tools the runner images carry: `readelf -n` and `objdump` (binutils, on `ubuntu-22.04` and `ubuntu-22.04-arm`), and `dwarfdump --uuid`, `otool -tv` (Xcode command line tools, on the macOS runners). Linux: the binary and the `.dbg` each carry a `.note.gnu.build-id`; require them equal, and require the binary to hold a `.gnu_debuglink` section naming the `.dbg` file (`readelf -p .gnu_debuglink`); `objdump -d` on the binary must print at least ten instruction lines for the entry symbol the script names (`nm`-style via `objdump -t`; choose the entry symbol the NativeAOT runtime exports, record the one you chose and how you found it in the Log, from a `readelf`/`objdump` run on a published binary in CI, since no Linux machine is assumed here). macOS: `dwarfdump --uuid <binary>` and `dwarfdump --uuid <dSYM>` must list the same UUID for the binary's architecture; `otool -tv <binary>` must print at least ten instruction lines. Detect the platform with `$IsLinux` and `$IsMacOS`. Write the text parsers as functions that take the tool's captured output so `-SelfTest` runs them over fixture strings (captured real output pasted from a CI run goes in a `Tasks`-free fixture inside the script), including a mismatching id; the live checks are exercised by the release.yml legs in BL-2930's dry run.

## Acceptance criteria

- [ ] `-SelfTest` on Windows exits 0 and runs the readelf build-id, readelf debuglink, objdump instruction-count, dwarfdump UUID and otool instruction-count parsers over fixtures, each with a passing and a failing fixture.
- [ ] The Log states that live Linux and macOS behaviour is proved by the release.yml legs wired in BL-2930 (this task has no Linux or macOS machine), and `Notes` names the exact `pwsh ./Test-NativeSymbols.ps1 -Binary ... -SymbolFile ...` command BL-2930 runs.
- [ ] A missing `readelf`, `objdump`, `dwarfdump` or `otool` on its platform exits 1 naming the tool; nothing is skipped silently.
- [ ] A Linux binary with no `.dbg` beside it, and a macOS binary with no `.dSYM`, each exit 1 with a distinct message.
- [ ] The platform dispatch keeps the Windows behaviour of BL-2928 unchanged: `-SelfTest` still covers it.
- [ ] No Python, no package; runs under `pwsh` on Windows, Linux and macOS.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
