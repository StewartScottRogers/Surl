---
id: BL-2666
title: Expose --allow-tcp-forwarding to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2665]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.TcpForwarding.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2666 — Expose --allow-tcp-forwarding to the in-process hosts

## Goal

A .NET test hosts an SSH bastion in process with the `SurlServerOptions` member the ADR-0051 amendment names, and an agent starts one through `start_server` with `--allow-tcp-forwarding` in `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. The C# twin is "an in-process Surl.Api SSH server as the bastion"; the agent twin is "a surl-mcp `start_server` bastion, so the opt-in should pass through `arguments`". BL-2665 added the option.

The `start_server` path goes through `StartServerSafetyCheck`. Record in Notes whether forwarding destinations should be confined to loopback unless `AllowNonLoopback` is set, as listen URLs are. If they should, add that check to `StartServerSafetyCheck.cs` and its tests, and add both files to this task's touches before starting.

## Acceptance criteria

- [ ] The `SurlServerOptions` member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [ ] A test in `SurlServerTests.TcpForwarding.cs` starts an `sftp` instance with the member, opens a `direct-tcpip` channel through the fake listener to the in-memory origin, and relays bytes.
- [ ] A test in `StartServerToolTests.cs` starts a bastion with `arguments: ["--allow-tcp-forwarding", ...]`, and the start log shows the warning.
- [ ] `Application/Surl.Api/CLAUDE.md` names the member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
