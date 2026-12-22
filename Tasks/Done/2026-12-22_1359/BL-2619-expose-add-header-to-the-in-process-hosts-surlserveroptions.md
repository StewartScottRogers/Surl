---
id: BL-2619
title: Expose --add-header to the in-process hosts (SurlServerOptions.ResponseHeaders, start_server arguments)
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2618]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ResponseHeaders.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2619 — Expose --add-header to the in-process hosts (SurlServerOptions.ResponseHeaders, start_server arguments)

## Goal

A .NET test sets `SurlServerOptions.ResponseHeaders`, and an agent passes `--add-header` in `start_server`'s `arguments`. Both get the same fields `surl` adds.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3. These twins want it: `structured-fields-read-typed-response-fields-in-csharp` (a `SurlServerOptions` setting), and the `-from-an-agent` twins of Structured Fields, RateLimit and Content-Digest (a `start_server` argument). ADR-0209 names the surfaces. BL-2618 added the option.

`SurlServerOptions.Cookies` (BL-1675) is the model: an `IList<string>` composed once per item by `SurlServerArguments.Compose`. `start_server`'s `arguments` already carry any `surl` word through `StartServerSafetyCheck`. If ADR-0209 decided on a dedicated field, add it to `Application/Surl.Mcp.UnitLibrary/StartServerTool.cs` too.

Oracle: upstream curl, pinned in BL-2621.

## Acceptance criteria

- [x] `SurlServerOptions.ResponseHeaders` exists with an XML doc comment, and each item is composed as `--add-header <item>` (a test in `SurlServerArgumentsTests.cs`). A null item is an `ArgumentException`; a bad item is `surl`'s refusal as `SurlServerStartException`.
- [x] A test in `SurlServerTests.ResponseHeaders.cs` starts an `http` instance with `Files` holding `/a.txt` and `ResponseHeaders = ["*=Repr-Digest: sha-256=:AAAA:"]`. The answer to `GET /a.txt` carries that field.
- [x] A test in `StartServerToolTests.cs` starts a server with `arguments: ["--add-header", "*=Cache-Status: surl; hit"]`, and `get_exchanges` shows the field in the answer.
- [x] `Application/Surl.Api/CLAUDE.md` names `ResponseHeaders`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0209 decided: no dedicated start_server field; --add-header travels in `arguments` only (decision 7). ResponseHeaders is composed after Cookies and before Seeds.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ResponseHeaders composes --add-header; tests in Api and Mcp; Surl.Api coverage 0 failing members
