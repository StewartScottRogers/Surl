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
completed:
---
# BL-2926 — Make trim and AOT warnings fail every native publish of surl and surl-mcp

## Goal

A trim, single-file or AOT analysis warning (IL2xxx, IL3xxx) produced while publishing `surl` or `surl-mcp` native fails the publish, with each warning reported per assembly.

## Context

ADR-0229, requirement items 1, 6 and 8 ("AOT and trim warnings block a release"). `TreatWarningsAsErrors` is already solution-wide, but warnings from the ILLink and ILCompiler steps at publish time are reported by their own tasks and have their own switches (`ILLinkTreatWarningsAsErrors`, `TrimmerSingleWarn=false` so each assembly's warnings are listed and not collapsed into one). Establish from https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/ and the SDK's `Microsoft.NET.Publish.targets` which properties apply to PublishAot in SDK 10.0.401, set them in the two csproj files in the same `PropertyGroup` as `PublishAot`, and comment why. Prove it by a temporary change in a scratch copy or an uncommitted edit that adds an IL3050 or IL2026 call (for example `System.Text.Json.JsonSerializer.Serialize(obj)` of an anonymous type) to `Application/Surl.Console` and publishing on Windows (`C:\Program Files (x86)\Microsoft Visual Studio\Installer` on PATH for vswhere); revert it before committing.

## Acceptance criteria

- [ ] With the planted call, `dotnet publish Application/Surl.Console -c Release -r win-x64` exits non-zero with an IL warning reported as an error; the command and the first matching output line are in the Log. The planted call is not in the commit.
- [ ] Without it, the same publish and `dotnet publish Application/Surl.Mcp -c Release -r win-x64` succeed with 0 warnings (the last lines of each build's output in the Log).
- [ ] The two csproj files carry the same settings and a comment naming ADR-0229.
- [ ] `dotnet pack` of both still produces the framework-dependent tool packages (the `_IsPacking` condition is unchanged).
- [ ] `dotnet build Surl.slnx -warnaserror` is clean.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
