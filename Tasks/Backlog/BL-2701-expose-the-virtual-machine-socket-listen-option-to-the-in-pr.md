---
id: BL-2701
title: Expose the virtual machine socket listen option to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2700]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitTests/StartServerSafetyCheckTests.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2701 — Expose the virtual machine socket listen option to the in-process hosts

## Goal

A .NET test sets the `SurlServerOptions` member ADR-0218 names, and an agent passes the option through `start_server`. `StartServerSafetyCheck` judges a VM socket address as ADR-0218 decides.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. The C# twin wants an in-process server on a Hyper-V socket; the agent twin wants a `start_server` server behind a Hyper-V relay. BL-2700 added the option.

The end-to-end proof that bytes cross a VM socket needs a VM, so it stays in BL-2698 and BL-2699's platform tests. Here the tests use the fake listener factory.

## Acceptance criteria

- [ ] The member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`). A bad value is `surl`'s refusal as `SurlServerStartException`.
- [ ] `StartServerSafetyCheck` accepts or refuses each VM address kind as ADR-0218 decides (tests in `StartServerSafetyCheckTests.cs`).
- [ ] A test in `StartServerToolTests.cs` starts a server with the option in `arguments` through the test host's fake listeners.
- [ ] `Application/Surl.Api/CLAUDE.md` names the member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both projects stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
