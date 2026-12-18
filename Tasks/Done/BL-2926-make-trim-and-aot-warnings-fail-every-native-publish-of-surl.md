---
id: BL-2926
title: Make trim and AOT warnings fail every native publish of surl and surl-mcp
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2919]
touches: [Application/Surl.Console/Surl.Console.csproj, Application/Surl.Mcp/Surl.Mcp.csproj]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2926 — Make trim and AOT warnings fail every native publish of surl and surl-mcp

## Goal

A trim, single-file or AOT analysis warning (IL2xxx, IL3xxx) produced while publishing `surl` or `surl-mcp` native fails the publish, with each warning reported per assembly.

## Context

ADR-0229, requirement items 1, 6 and 8 ("AOT and trim warnings block a release"). `TreatWarningsAsErrors` is already solution-wide, but warnings from the ILLink and ILCompiler steps at publish time are reported by their own tasks and have their own switches (`ILLinkTreatWarningsAsErrors`, `TrimmerSingleWarn=false` so each assembly's warnings are listed and not collapsed into one). Establish from https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/ and the SDK's `Microsoft.NET.Publish.targets` which properties apply to PublishAot in SDK 10.0.401, set them in the two csproj files in the same `PropertyGroup` as `PublishAot`, and comment why. Prove it by a temporary change in a scratch copy or an uncommitted edit that adds an IL3050 or IL2026 call (for example `System.Text.Json.JsonSerializer.Serialize(obj)` of an anonymous type) to `Application/Surl.Console` and publishing on Windows (`C:\Program Files (x86)\Microsoft Visual Studio\Installer` on PATH for vswhere); revert it before committing.

## Acceptance criteria

- [x] With the planted call, `dotnet publish Application/Surl.Console -c Release -r win-x64` exits non-zero with an IL warning reported as an error; the command and the first matching output line are in the Log. The planted call is not in the commit.
- [x] Without it, the same publish and `dotnet publish Application/Surl.Mcp -c Release -r win-x64` succeed with 0 warnings (the last lines of each build's output in the Log).
- [x] The two csproj files carry the same settings and a comment naming ADR-0229.
- [x] `dotnet pack` of both still produces the framework-dependent tool packages (the `_IsPacking` condition is unchanged).
- [x] `dotnet build Surl.slnx -warnaserror` is clean.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Verified switches. Microsoft docs (Context7, dotnet/docs trimming-options.md): ILLinkTreatWarningsAsErrors, TrimmerSingleWarn. Read on disk: Microsoft.NET.ILLink.targets defaults ILLinkTreatWarningsAsErrors from TreatWarningsAsErrors and TrimmerSingleWarn to true; Microsoft.NETCore.Native.targets (ILCompiler 10.0.13) defaults IlcTreatWarningsAsErrors from TreatWarningsAsErrors, passes its warn-as-error switch when true and a single-warn switch when TrimmerSingleWarn is true. Set all three explicitly in both csproj (ILLinkTreatWarningsAsErrors=true, IlcTreatWarningsAsErrors=true, TrimmerSingleWarn=false).
- 2026-12-17: Planted JsonSerializer.Serialize(new { A = 1 }) in Surl.Console: `dotnet publish Application/Surl.Console -c Release -r win-x64` exit 1, first line `Planted.cs(1,88): error IL2026: Using member 'System.Text.Json.JsonSerializer.Serialize<TValue>(TValue, JsonSerializerOptions)' which has 'RequiresUnreferencedCodeAttribute'...` plus error IL3050. Note: these two came from the compile-time analyzers (IsAotCompatible) as errors; the linker and ILCompiler switches act on warnings the analyzers cannot see, and TreatWarningsAsErrors already fed their defaults, so the explicit settings pin that rather than change today's result. Planted file removed, not committed.
- 2026-12-17: Without it: Surl.Console win-x64 native publish exit 0 (any warning would be an error); Surl.Mcp ends `Build succeeded. 0 Warning(s) 0 Error(s)`. No existing warnings found. dotnet pack of both still makes Surly.Surl.Console and Surly.Surl.Mcp 1.0.0 nupkg (framework-dependent, _IsPacking condition unchanged).
- 2026-12-17: Doing -> Done. surl and surl-mcp native publishes fail on any IL trim or AOT warning, listed per assembly
