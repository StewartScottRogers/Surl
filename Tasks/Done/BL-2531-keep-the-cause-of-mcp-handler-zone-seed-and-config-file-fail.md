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
completed: 2026-12-10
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

- [x] An MCP tool or resource handler failure writes one stderr line (method, tool or resource name, exception type and
      message); the wire answer stays as ADR-0103 requires. Test.
- [x] `SurlServerZones` catches only the refusal types the zone seed throws and passes the inner exception; any other
      exception propagates. Test.
- [x] A config file read failure keeps its reason in `Surl.Api`'s failure text; for `surl -K`, the text follows what
      pinned upstream curl does (record the measurement or existing pin in the Log). Tests.
- [x] The `Surl.Api` docs state what happens when a response override throws.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for every library whose production code changed (each
      measured separately).

## Log

- 2026-12-10: Created by the coordinator from the silent-failure audit (findings 4, 6, 10, 11).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Finding 4 reproduced (no report existed; new McpHandlerFailureReportTests): `McpSessionOptions.HandlerFailureReporter` is told `<method> <tool or uri> failed: <type>: <message>` for each handler or provider that throws; `Surl.Mcp` writes it to stderr as `surl-mcp: ...`; the wire answer is still -32603 without the text. Surl.Mcp's Program.cs was touched though not in `touches`.
- 2026-12-10: Finding 6 reproduced (three tests failed against the old catch): `SurlServerZones.SeedAsync` now catches only `DnsZoneFileException` and `InvalidOperationException` (no dns listen URL) and passes them as the inner exception of `SurlSeedRefusedException`; anything else (an ArgumentNullException in the test) propagates.
- 2026-12-10: Finding 10 reproduced for Surl.Api: `ApiConfigFileSource` keeps the read failure's message and `SurlServerArguments.Parse` appends it (`(37) Could not read config file X: <reason>`). For `surl -K` nothing changed: ADR-0101 M11/M12 measured pinned upstream curl 8.21.0 (exit 26, `curl: cannot read config from 'missing.cfg'`, no reason either), and decision 5 row 1 records surl's own `(37) Could not read config file <file>` as a deliberate departure pinned by CommandLineParserConfigFileTests, CommandLineRunnerConfigFileTests and AiHelpTextTests; curl gives no reason to follow, so no new measurement was made.
- 2026-12-10: Finding 11 confirmed deliberate (ADR-0124 decision 5); Surl.Api's README now says so.
- 2026-12-10: Rebased on origin/factory/phase-1: build clean with -warnaserror, fast tests 83 projects Passed, 0 Failed; Measure-CodeQuality.ps1 -Library Surl.McpServing.UnitLibrary, Surl.Api and Surl.Mcp each 0 failing members.
- 2026-12-10: Doing -> Done. A handler, zone seed or config file failure now keeps its cause: stderr line for MCP handlers, inner exception for zone seeds, reason in Surl.Api's config file text
