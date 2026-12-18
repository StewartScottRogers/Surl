---
id: BL-2936
title: Write the developer guide to Native AOT, managed debugging and native debugging, and mark NFR-021 Enforced
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2925, BL-2926, BL-2927, BL-2933, BL-2935]
touches: [Documentation/Wiki/Native-AOT-And-Debugging.md, Documentation/Wiki/Home.md, Application/Surl.Api/README.md, Documentation/Product/Requirements.md]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2936 — Write the developer guide to Native AOT, managed debugging and native debugging, and mark NFR-021 Enforced

## Goal

A developer can read one wiki page and learn how to build, publish, package, debug (managed and native) and validate Surl for Native AOT, what CI checks by machine, what stays manual, and the Native AOT limits.

## Context

ADR-0229 and requirement item 9 ("Native AOT limitations documented"), and the deliverable "developer docs". Write only what the code and workflow now do (the align-and-document rule: every statement true of the repository as it is). Read the files the earlier tasks built: `Directory.Build.props`, the three packable csproj, `Application/Surl.Api.AotConsumer`, `AotPolicyTests.cs`, the scripts `Test-NuGetSymbolPackages.ps1`, `Test-SourceLinkInPackages.ps1`, `Test-NativeSymbols.ps1`, `Test-AotConsumer.ps1`, `Test-NativeDebugSession.ps1`, and `.github/workflows/release.yml`. Sections of `Documentation/Wiki/Native-AOT-And-Debugging.md`: the policy in four lines (libraries are AOT-compatible, never `PublishAot`; only `surl`, `surl-mcp` and the consumer publish native); Test A, managed (what `.snupkg` and Source Link give, how Visual Studio and VS Code load them, a stepping walk-through, which scripts check it); Test B, native (symbol format per platform, `.pdb`/`.dbg`/`.dSYM`, the symbol archives on the release, how to open them in WinDbg or Visual Studio, gdb and lldb, how to disassemble with `dumpbin /disasm`, `objdump -d`, `otool -tv`), stating that one does not substitute for the other; the release gate (list each job and script); the limits (reflection-based serialization needs a source-generated context, no `Assembly.Load` of plug-ins, no `Reflection.Emit`, `Surl.Api` is managed and published native by its consumer, stripped symbols need their separate artifact, a portable PDB is no use for native frames, debugging an optimized native build shows inlined code); how to run each script locally in one command each. Link it from `Documentation/Wiki/Home.md`, add a "Using Surl.Api from a Native AOT app" section to `Application/Surl.Api/README.md` (package reference, `PublishAot`, what warnings to expect: none), and change NFR-021 in `Documentation/Product/Requirements.md` from Draft to Enforced naming the job and scripts.

## Acceptance criteria

- [ ] `Documentation/Wiki/Native-AOT-And-Debugging.md` exists with the sections above; every script, project and job it names exists at the path it gives (check with `Test-Path` and `Select-String` over the repository; the command and result in the Log).
- [ ] The guide has a table "Checked by machine in CI / Checked by hand" with one row per requirement item 1 to 9 and the check that covers it, and the manual rows name BL-2937.
- [ ] Every command in the guide was run by you or is copied from a script's own usage text, and the Log says which.
- [ ] `Documentation/Wiki/Home.md` links the page; `Application/Surl.Api/README.md` has the Native AOT section with a consumer snippet that matches `Application/Surl.Api.AotConsumer/Program.cs`.
- [ ] NFR-021 reads Enforced and names its enforcers exactly as they exist on the board.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean (the README ships in the package; `Surl.Api.UnitTests` still pass).

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
