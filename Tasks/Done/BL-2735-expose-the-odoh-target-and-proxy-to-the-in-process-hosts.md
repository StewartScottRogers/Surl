---
id: BL-2735
title: Expose the ODoH target and proxy to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2734]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ObliviousDoh.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2735 — Expose the ODoH target and proxy to the in-process hosts

## Goal

A .NET test turns on the ODoH target and proxy with the `SurlServerOptions` members ADR-0222 names, and an agent does it through `start_server`'s `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15 ("and its C# and agent twins"). BL-2734 added the options. A test of an extended server sets `AreExtensionsTurnedOn = true`.

## Acceptance criteria

- [x] The members are `OdohTarget`, `OdohProxy`, `OdohKey` (hex string), `OdohSeed` (`long?`) and `OdohProxyInsecure` (ADR-0222 decision 6); they exist with XML doc comments, each composed as its option (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.ObliviousDoh.cs` fetches the configs, sends a sealed query through the proxy over the fake listener, and opens the zone's answer.
- [x] A test in `StartServerToolTests.cs` starts with the options in `arguments`, and `get_exchanges` shows the proxy and target exchanges.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 names the five SurlServerOptions members; criterion adjusted.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Surl.Api measured 100% line, 100% branch, worst CRAP 9, CA1502 clean. The proxy relay is proved on two real loopback instances (Surl.Api) and through start_server against a real target (Surl.Mcp).
- 2026-12-12: Doing -> Done. Surl.Api OdohTarget, OdohProxy, OdohKey, OdohSeed and OdohProxyInsecure; Api and start_server tests; Surl.Api 100/100
