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
completed: 2026-12-17
---
# BL-2929 — Extend Test-NativeSymbols.ps1 to Linux and macOS: ELF build id against .dbg, Mach-O UUID against .dSYM, disassembly

## Goal

`Test-NativeSymbols.ps1` on Linux checks the ELF build id of `surl` against its `.dbg`, and on macOS the Mach-O UUID against its `.dSYM`, and on each shows that machine-code disassembly is available.

## Context

ADR-0229 decision 3; requirement items 4 and 6. Add Linux and macOS functions to the script BL-2928 created, using only tools the runner images carry: `readelf -n` and `objdump` (binutils, on `ubuntu-22.04` and `ubuntu-22.04-arm`), and `dwarfdump --uuid`, `otool -tv` (Xcode command line tools, on the macOS runners). Linux: the binary and the `.dbg` each carry a `.note.gnu.build-id`; require them equal, and require the binary to hold a `.gnu_debuglink` section naming the `.dbg` file (`readelf -p .gnu_debuglink`); `objdump -d` on the binary must print at least ten instruction lines for the entry symbol the script names (`nm`-style via `objdump -t`; choose the entry symbol the NativeAOT runtime exports, record the one you chose and how you found it in the Log, from a `readelf`/`objdump` run on a published binary in CI, since no Linux machine is assumed here). macOS: `dwarfdump --uuid <binary>` and `dwarfdump --uuid <dSYM>` must list the same UUID for the binary's architecture; `otool -tv <binary>` must print at least ten instruction lines. Detect the platform with `$IsLinux` and `$IsMacOS`. Write the text parsers as functions that take the tool's captured output so `-SelfTest` runs them over fixture strings (captured real output pasted from a CI run goes in a `Tasks`-free fixture inside the script), including a mismatching id; the live checks are exercised by the release.yml legs in BL-2930's dry run.

## Acceptance criteria

- [x] `-SelfTest` on Windows exits 0 and runs the readelf build-id, readelf debuglink, objdump instruction-count, dwarfdump UUID and otool instruction-count parsers over fixtures, each with a passing and a failing fixture.
- [x] The Log states that live Linux and macOS behaviour is proved by the release.yml legs wired in BL-2930 (this task has no Linux or macOS machine), and `Notes` names the exact `pwsh ./Test-NativeSymbols.ps1 -Binary ... -SymbolFile ...` command BL-2930 runs.
- [x] A missing `readelf`, `objdump`, `dwarfdump` or `otool` on its platform exits 1 naming the tool; nothing is skipped silently.
- [x] A Linux binary with no `.dbg` beside it, and a macOS binary with no `.dSYM`, each exit 1 with a distinct message.
- [x] The platform dispatch keeps the Windows behaviour of BL-2928 unchanged: `-SelfTest` still covers it.
- [x] No Python, no package; runs under `pwsh` on Windows, Linux and macOS.

## Notes

- Deviation from the Context, by the coordinator's brief: the ELF build id, `.gnu_debuglink` and Mach-O `LC_UUID` are parsed by hand from the files' bytes (`Read-ElfIdentity`, `Read-MachOUuids`), not from `readelf` and `dwarfdump` output, so `-SelfTest` runs on any OS over in-memory fixtures. Only the disassemblers are tools: `objdump` on Linux, `otool` on macOS; a missing one exits 1 naming it (`Find-RequiredTool`). The self-test's fixtures therefore cover the byte parsers (valid, truncated, not-an-ELF/Mach-O, big-endian, no note, no UUID, mismatching id) and the `objdump` and `otool` instruction counters, each with a passing and a failing case.
- Linux disassembly: `objdump -d --no-show-raw-insn --start-address=<e_entry> --stop-address=<e_entry+512>`; the entry point is read from the ELF header, so no symbol name is guessed. In CI `objdump -t` showed it is the local function `_start` (linux-x64 `0x411d0`, linux-arm64 `0x43fc0`). macOS: `otool -tv`, first 200 lines, at least ten lines of the form `<address><tab><mnemonic>`.
- Default symbol file: `<binary>.dbg` on Linux, `<binary>.dSYM` on macOS. The `.dSYM`'s DWARF Mach-O is `Contents/Resources/DWARF/<binary name>`, or the only file in that folder.
- BL-2930 runs, per binary: `pwsh -NoProfile -File ./Test-NativeSymbols.ps1 -Binary publish/surl -SymbolFile publish/surl.dbg` (Linux), `... -SymbolFile publish/surl.dSYM` (macOS), and the same with `publish-mcp/surl-mcp` and `publish-mcp/surl-mcp.dbg` or `.dSYM`.
- Live proof: `ci.yml` got a `native_symbols` dispatch input and a `native-symbols` job (the other jobs skip when it is true); `gh workflow run` finds a workflow only if it exists on the default branch, so a new workflow file could not be dispatched. The job publishes `surl` and `surl-mcp` native and runs the self-test and the check on `ubuntu-22.04`, `ubuntu-22.04-arm`, `macos-15-intel` and `macos-latest`, after printing `readelf` and `dwarfdump` readings of the same files.
## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Live Linux and macOS behaviour proved by ci.yml run 50201895481 (dispatched once on factory/native-symbols-bl2929 with native_symbols=true): linux-x64, linux-arm64, osx-x64 and osx-arm64 all green. Build ids and UUIDs the script matched equal what readelf and dwarfdump printed (e.g. linux-x64 surl 96107745e2d07ba72fa7c9adf03b5664723acca0, osx-arm64 surl 9E4CBA65-4084-379C-A3F0-B6DED83B1FA6). The release.yml legs wired in BL-2930 will run the same script on every release.
- 2026-12-17: Doing -> Done. Test-NativeSymbols.ps1 checks the ELF build id and debuglink on Linux and the Mach-O UUID on macOS, proved by CI run 50201895481 on all four runners
