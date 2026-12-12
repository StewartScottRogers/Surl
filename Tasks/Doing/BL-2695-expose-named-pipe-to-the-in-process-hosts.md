---
id: BL-2695
title: Expose --named-pipe to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2694]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.NamedPipe.cs, Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitTests/StartServerSafetyCheckTests.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2695 — Expose --named-pipe to the in-process hosts

## Goal

A .NET test serves HTTP on a pipe through the `SurlServerOptions` member ADR-0217 names, and an agent does it with `--named-pipe` in `start_server`'s `arguments`. The pipe counts as local for `StartServerSafetyCheck`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. The C# twin wants an in-process `Surl.Api` server on a pipe; the agent twin wants `start_server` on a pipe. BL-2694 added the option.

`StartServerSafetyCheck` already treats a Unix domain socket as loopback. Give a named pipe the same treatment, as ADR-0217 decides.

## Acceptance criteria

- [ ] The member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [ ] A test in `SurlServerTests.NamedPipe.cs`, marked `[OSCondition(OperatingSystems.Windows)]`, starts through the public `StartAsync` on a random pipe name and fetches a file over a `NamedPipeClientStream`.
- [ ] `StartServerSafetyCheck` accepts a pipe without `AllowNonLoopback` (a test in `StartServerSafetyCheckTests.cs`), and a test in `StartServerToolTests.cs` starts a pipe server through `start_server`.
- [ ] `Application/Surl.Api/CLAUDE.md` names the member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass on every platform, and `Surl.Api` and `Surl.Mcp.UnitLibrary` stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
