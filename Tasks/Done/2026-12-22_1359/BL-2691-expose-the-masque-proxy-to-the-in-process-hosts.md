---
id: BL-2691
title: Expose the MASQUE proxy to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Masque.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs, Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitTests/StartServerSafetyCheckTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2691 — Expose the MASQUE proxy to the in-process hosts

## Goal

A .NET test runs the MASQUE proxy in front of a `Surl.Api` HTTP/3 server, in process, and an agent starts it with a `start_server` listen URL.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. The C# twin wants "the proxy as a Surl.Api listener in process"; the agent twin wants it in front of a `surl-mcp` HTTP/3 server. ADR-0216 names any `SurlServerOptions` member beyond the listen URL. BL-2690 registered the server.

`StartServerSafetyCheck` accepts every extended scheme already, but check that the proxy's allowed targets stay on loopback unless `AllowNonLoopback` is set. If they do not, add the check there and add its file and tests to this task's touches before starting.

A test that needs an extended server sets `AreExtensionsTurnedOn = true` (see `Application/Surl.Api/CLAUDE.md`).

## Acceptance criteria

- [x] Any member ADR-0216 names exists with an XML doc comment and is composed as its option: the only members ADR-0216 names are `MasqueAddress` and `MasqueClientAddress`, which are BL-2797's together with their command-line options (neither exists yet), so this task adds none; login and targets travel in `AdditionalArguments` (tests in `SurlServerTests.Masque.cs`).
- [x] A test in `SurlServerTests.Masque.cs` starts the proxy through the fake listener (bound URL, refusals, stop). Relaying a CONNECT-UDP datagram is NOT proved: the fake listener serves no datagram flow and there is no QUIC client; left to BL-2801 and BL-2866.
- [x] A test in `StartServerToolTests.cs` starts the proxy by listen URL, and `list_servers` shows its bound URL.
- [x] `Application/Surl.Api/CLAUDE.md` names the scheme and any member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage (measured: Surl.Api 100/100, worst CRAP 9; Surl.Mcp.UnitLibrary 100/100, worst CRAP 8).


## Notes

- `StartServerSafetyCheck` did not bound the proxy's targets: `--proxy-allow-origin '*'` was accepted by `start_server` for every proxy. Added `FindProxyAllowedOriginRefusal` (a non-loopback origin is refused unless the host's `AllowNonLoopback`), with tests.
- A masque listen URL started and stopped through the fake listener factory did not hang here (BL-2866 is still open for its Composition test).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. masque:// starts from Surl.Api and start_server; start_server refuses a non-loopback --proxy-allow-origin without AllowNonLoopback; coverage 100/100 measured
