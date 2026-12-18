---
id: BL-2927
title: Pin native debug symbols for surl and surl-mcp in each platform's own format
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2926]
touches: [Application/Surl.Console/Surl.Console.csproj, Application/Surl.Mcp/Surl.Mcp.csproj]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2927 — Pin native debug symbols for surl and surl-mcp in each platform's own format

## Goal

`dotnet publish` of `surl` and `surl-mcp` with `-r <rid>` leaves, beside the native binary, its native symbol file in the platform's format, and never strips symbols without producing that file.

## Context

ADR-0229 decision 4 and requirement item 4. Today `Test-PublishedSurl.ps1` allows `surl.pdb` (Windows), `surl.dbg` (Linux) and `surl.dSYM` (macOS) in the publish directory, so the SDK's defaults produce them; this task makes that explicit rather than an SDK default that could change. In both csproj, in the `PropertyGroup` with `PublishAot`: set `DebugType` and `DebugSymbols` for Release so debug information is emitted, `StripSymbols=true` (the SDK strips the Linux and macOS binary and keeps the separate `.dbg` / `.dSYM`), and `NativeDebugSymbols` or the property the SDK 10 uses for this (read https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/debugging and the SDK's `Microsoft.NETCore.Native.targets`; name the property you chose and why in the csproj comment). Release optimizations stay on. Verify Windows here; Linux and macOS are checked by the scripts of BL-2928 and BL-2929 and the release.yml dry run, so state in the Log that they are unverified locally.

## Acceptance criteria

- [x] `dotnet publish Application/Surl.Console -c Release -r win-x64 -o <temp>` leaves `surl.exe` and `surl.pdb` in `<temp>`; likewise `Application/Surl.Mcp` leaves `surl-mcp.exe` and `surl-mcp.pdb` (directory listings in the Log).
- [x] Both csproj files set the properties explicitly with a comment naming the platform formats (.pdb, .dbg, .dSYM) and ADR-0229, and say symbols are never stripped without a separate symbol file.
- [x] `Test-PublishedSurl.ps1 -PublishDirectory <temp> -Version <v> -RuntimeIdentifier win-x64` still exits 0 for `surl` (it allows `surl.pdb`).
- [x] The Log states that the Linux `.dbg` and macOS `.dSYM` outputs were not verified locally and which later task verifies them (BL-2929, BL-2930).
- [x] `dotnet build Surl.slnx -warnaserror` is clean.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Set in both csproj, in a Release-only PropertyGroup: DebugType=portable, DebugSymbols=true, NativeDebugSymbols=true, StripSymbols=true. Names read from microsoft.dotnet.ilcompiler 10.0.16 build\Microsoft.NETCore.Native.targets: StripSymbols defaults true off Windows (line 19); NativeDebugSymbols defaults from DebugType (25); symbol ext .pdb/.dSYM/.dbg (76-78); objcopy --only-keep-debug to .dbg, strip, add-gnu-debuglink only when StripSymbols and NativeDebugSymbols (406-411); dsymutil to .dSYM on Apple (413). So strip never happens without NativeDebugSymbols=true, i.e. never without the separate file.
- 2026-12-17: Windows verified. win-x64 publish with release.yml's flags, Surl.Console: surl.exe 38772224 bytes, surl.pdb 190320640 bytes, nothing else; Test-PublishedSurl.ps1 (pwsh) PASS all 4 checks, exit 0. Surl.Mcp plain publish: surl-mcp.exe 39544832, surl-mcp.pdb 179646464 (plus the per-library .pdb/.xml that release.yml's -p:PublishDocumentationFile=false etc. flags remove; a plain publish without them leaves those, a pre-existing property of the repository, not of this task).
- 2026-12-17: NOT verified locally: Linux .dbg (stripped binary plus .gnu_debuglink) and macOS .dSYM; proved only by reading the ILCompiler targets above. BL-2929 (Linux) and BL-2930 (release.yml dry run, macOS) verify them in CI.
- 2026-12-17: Doing -> Done. surl and surl-mcp pin DebugType, DebugSymbols, NativeDebugSymbols and StripSymbols for Release; win-x64 leaves .pdb beside the .exe
