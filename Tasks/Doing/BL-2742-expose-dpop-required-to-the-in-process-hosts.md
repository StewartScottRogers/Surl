---
id: BL-2742
title: Expose --dpop-required to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741, BL-2823]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Dpop.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2742 — Expose --dpop-required to the in-process hosts

## Goal

A .NET test requires DPoP with the `SurlServerOptions` member ADR-0223 names, and sees a valid proof served and a replayed one refused. An agent turns it on through `start_server`'s `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17 ("A replayed proof refused would serve the C# twin"). BL-2741 added the option.

## Acceptance criteria

- [ ] The member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [ ] A test in `SurlServerTests.Dpop.cs` sends a proof built in the test through the fake listener, is served, replays it, and gets `invalid_dpop_proof`.
- [ ] A test in `StartServerToolTests.cs` starts with the option in `arguments`, and `get_exchanges` shows the `401` and its `WWW-Authenticate`.
- [ ] `Application/Surl.Api/CLAUDE.md` names the member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
