---
id: BL-2682
title: Expose the OHTTP relay and gateway to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2681]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ObliviousHttp.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2682 — Expose the OHTTP relay and gateway to the in-process hosts

## Goal

A .NET test runs a relay and a gateway as `Surl.Api` instances in front of a `Surl.Api` target, and an agent does the same with `start_server`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. The C# twin wants "the relay and gateway as Surl.Api listeners in process, in front of the Surl.Api target"; the agent twin wants them as `surl-mcp` listeners. ADR-0215 names the members. BL-2681 added the options.

## Acceptance criteria

- [x] The members `OhttpGatewayPath`, `OhttpRelays`, `OhttpKey` and `OhttpSeed` exist with XML doc comments, each composed as its option (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.ObliviousHttp.cs` starts a gateway instance with a file, reads its key configuration, seals a `GET` with a test client built from `Surl.ObliviousHttp`, and opens the sealed `200` holding the file.
- [x] A test in `StartServerToolTests.cs` starts a gateway through `start_server`, and `get_exchanges` shows the `message/ohttp-res` answer.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decision 7: the members are OhttpGatewayPath, OhttpRelays (path and gateway URL pairs), OhttpKey (hex digits as a string) and OhttpSeed; start_server takes the option names through arguments; get_exchanges shows the outer exchange and the ObliviousRequestEvent.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Built OhttpGatewayPath, OhttpRelays (SurlObliviousRelay), OhttpKey, OhttpSeed and OhttpRelayInsecure; ADR-0215 Amendment 4 decides no StartServerSafetyCheck rule for --ohttp-relay. Surl.Api measured 100% line, 100% branch.
- 2026-12-12: Doing -> Done. Surl.Api and surl-mcp start an OHTTP gateway and relay through typed options and start_server arguments
