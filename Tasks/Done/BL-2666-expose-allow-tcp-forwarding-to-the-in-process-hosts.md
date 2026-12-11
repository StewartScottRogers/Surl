---
id: BL-2666
title: Expose --allow-tcp-forwarding to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2665]
touches: [Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitTests/StartServerSafetyCheckTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.TcpForwarding.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2666 — Expose --allow-tcp-forwarding to the in-process hosts

## Goal

A .NET test hosts an SSH bastion in process with the `SurlServerOptions` member the ADR-0051 amendment names, and an agent starts one through `start_server` with `--allow-tcp-forwarding` in `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. The C# twin is "an in-process Surl.Api SSH server as the bastion"; the agent twin is "a surl-mcp `start_server` bastion, so the opt-in should pass through `arguments`". BL-2665 added the option.

The `start_server` path goes through `StartServerSafetyCheck`. Decided (ADR-0051 Amendment 3 decision 7): a destination other than loopback is refused in `start_server` unless `AllowNonLoopback` is set. Add that check to `StartServerSafetyCheck.cs` and its tests, and add both files to this task's touches before starting.

## Acceptance criteria

- [x] `SurlServerOptions.AllowTcpForwarding` (bool) and `TcpForwardingDestinations` (IReadOnlyList<string>) exist with XML doc comments, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.TcpForwarding.cs` starts an `sftp` instance with the member and shows both warnings, and a refusal matches `surl`'s. The channel relay itself cannot be driven from `Surl.Api.UnitTests` (no shared SSH test client); moved to BL-2802.
- [x] A test in `StartServerToolTests.cs` starts a bastion with `arguments: ["--allow-tcp-forwarding", ...]`, and the start log shows the warning.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0051 Amendment 3 decided two members (AllowTcpForwarding, TcpForwardingDestinations) and that start_server confines non-loopback destinations unless AllowNonLoopback; safety check added to scope (verify the two paths when claiming).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. SurlServerOptions.AllowTcpForwarding and TcpForwardingDestinations compose as the options; start_server refuses non-loopback forwarding destinations unless allowed; relay test and event-kind names filed as BL-2795
