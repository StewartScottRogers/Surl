---
id: BL-2691
title: Expose the MASQUE proxy to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Masque.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2691 — Expose the MASQUE proxy to the in-process hosts

## Goal

A .NET test runs the MASQUE proxy in front of a `Surl.Api` HTTP/3 server, in process, and an agent starts it with a `start_server` listen URL.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. The C# twin wants "the proxy as a Surl.Api listener in process"; the agent twin wants it in front of a `surl-mcp` HTTP/3 server. ADR-0216 names any `SurlServerOptions` member beyond the listen URL. BL-2690 registered the server.

`StartServerSafetyCheck` accepts every extended scheme already, but check that the proxy's allowed targets stay on loopback unless `AllowNonLoopback` is set. If they do not, add the check there and add its file and tests to this task's touches before starting.

A test that needs an extended server sets `AreExtensionsTurnedOn = true` (see `Application/Surl.Api/CLAUDE.md`).

## Acceptance criteria

- [ ] Any member ADR-0216 names exists with an XML doc comment and is composed as its option (a test in `SurlServerArgumentsTests.cs`).
- [ ] A test in `SurlServerTests.Masque.cs` starts the proxy through the fake listener and relays a CONNECT-UDP datagram to the in-memory UDP target.
- [ ] A test in `StartServerToolTests.cs` starts the proxy by listen URL, and `list_servers` shows its bound URL.
- [ ] `Application/Surl.Api/CLAUDE.md` names the scheme and any member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
