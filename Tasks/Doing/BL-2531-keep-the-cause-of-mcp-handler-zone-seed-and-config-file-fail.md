---
id: BL-2531
title: Keep the cause of MCP handler, zone seed and config file failures
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.McpServing.UnitLibrary/McpToolMethods.cs, Protocols/Http/Surl.McpServing.UnitLibrary/McpResourceMethods.cs, Protocols/Http/Surl.McpServing.UnitTests, Application/Surl.Api/SurlServerZones.cs, Application/Surl.Api/ApiConfigFileSource.cs, Application/Surl.Api/ResponseOverrideHook.cs, Application/Surl.Api/README.md, Application/Surl.Console/DiskConfigFileSource.cs, Application/Surl.Cli.UnitLibrary/CommandLineParser.cs, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2531 — Keep the cause of MCP handler, zone seed and config file failures

## Goal

When a tool call, a zone seed or a config file read fails, the person or agent reading the result can tell why.

## Context

From the 2026-12-10 silent-failure audit (read from code; reproduce each with a test first):
4. `Surl.McpServing/McpToolMethods.cs:82-86` and `McpResourceMethods.cs:81-85` turn any exception into `-32603 Internal
   error` with no log line; the CA1031 comment justifies keeping the session, not dropping the cause.
6. `Surl.Api/SurlServerZones.cs:56` `catch (Exception refused) when (...)` relabels any bug (IO, NullReference) as
   `SurlSeedRefusedException(Zones, ...)` without an inner exception.
10. `Surl.Api/ApiConfigFileSource.cs:19-26`, `Surl.Console/DiskConfigFileSource.cs:32`, `CommandLineParser.cs:492-497`:
   missing file, permission denied and bad path all become `(37) Could not read config file X` with no reason. Check what
   upstream curl prints for `-K` on a missing file before changing `surl`'s text (it may be pinned by a conformance test).
11. `Surl.Api/ResponseOverrideHook.cs:106-109`: a throwing override publishes `HookFailedEvent` and serves the real answer;
   likely deliberate (ADR-0124) — confirm the docs say so.

## Acceptance criteria

- [ ] An MCP tool or resource handler failure writes one stderr line (method, tool or resource name, exception type and
      message); the wire answer stays as ADR-0103 requires. Test.
- [ ] `SurlServerZones` catches only the refusal types the zone seed throws and passes the inner exception; any other
      exception propagates. Test.
- [ ] A config file read failure keeps its reason in `Surl.Api`'s failure text; for `surl -K`, the text follows what
      pinned upstream curl does (record the measurement or existing pin in the Log). Tests.
- [ ] The `Surl.Api` docs state what happens when a response override throws.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for every library whose production code changed (each
      measured separately).

## Log

- 2026-12-10: Created by the coordinator from the silent-failure audit (findings 4, 6, 10, 11).
- 2026-12-10: Backlog -> Doing.
