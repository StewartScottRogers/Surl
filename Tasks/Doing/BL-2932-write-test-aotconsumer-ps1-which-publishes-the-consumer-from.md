---
id: BL-2932
title: Write Test-AotConsumer.ps1, which publishes the consumer from the packed package with warnings as errors, runs it and checks its native symbols
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2928, BL-2931]
touches: [Test-AotConsumer.ps1]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2932 — Write Test-AotConsumer.ps1, which publishes the consumer from the packed package with warnings as errors, runs it and checks its native symbols

## Goal

`Test-AotConsumer.ps1 -PackageDirectory <dir> -Version <v> -RuntimeIdentifier <rid>` publishes the consumer app against the packed `Surly.Surl.Api` with Native AOT, fails on any AOT or trim warning, runs the result, and checks its native symbols and disassembly.

## Context

ADR-0229 decision 3; requirement items 6 and 8. PowerShell 7 at the repository root, conventions of `Test-PublishedSurl.ps1`. Steps, each named in its failure message: (1) the package directory holds `Surly.Surl.Api.<v>.nupkg`; (2) the consumer's local feed folder (`Application/Surl.Api.AotConsumer/packages-local`) is emptied, then filled with the package (so no stale package is used) and `~/.nuget/packages/surly.surl.api/<v>` is removed first so the restore proves it read this package; (3) `dotnet publish Application/Surl.Api.AotConsumer -c Release -r <rid> -p:SurlApiVersion=<v> -p:PublishAot=true -p:TreatWarningsAsErrors=true -p:TrimmerSingleWarn=false -o <temp>` with output captured; exit code must be 0 and the output must hold no line matching `warning (IL\d{4}|NETSDK\d+|NU\d{4})` and no `ILC :` warning line; (4) run the published executable with a 30-second limit: exit 0 and a first stdout line `AotConsumer ok`; (5) the executable has no `*.dll` beside it (one native file) and its symbol file exists; (6) `Test-NativeSymbols.ps1` on the executable and the symbol file exits 0, which also covers disassembly. Expose the warning filter and the output check as functions and give `-SelfTest` fixtures: a clean publish log, a log with `warning IL3050`, a log with `warning IL2026` from an assembly, a log with a NuGet `NU1603`.

## Acceptance criteria

- [ ] On Windows, after packing Surl.Api as in BL-2931 (`-p:Version=0.0.0-consumer`), `Test-AotConsumer.ps1 -PackageDirectory <dir> -Version 0.0.0-consumer -RuntimeIdentifier win-x64` exits 0 and prints one `ok` per step (output in the Log).
- [ ] `-SelfTest` exits 0 and proves the warning filter fires on IL3050, IL2026 and NU1603 fixtures and stays quiet on the clean log.
- [ ] Running it with the `-PackageDirectory` of a directory that holds no package exits 1 at step 1, and with a package of another version exits 1 at step 3 (restore fails), each with its own message.
- [ ] The script never writes outside `Application/Surl.Api.AotConsumer/packages-local`, `bin`, `obj` and the temp directory.
- [ ] No Python, no package; runs under `pwsh`.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
