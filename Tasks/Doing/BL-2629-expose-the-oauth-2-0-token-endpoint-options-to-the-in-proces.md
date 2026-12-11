---
id: BL-2629
title: Expose the OAuth 2.0 token endpoint options to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2627]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.OAuth2.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2629 — Expose the OAuth 2.0 token endpoint options to the in-process hosts

## Goal

A .NET test sets the token endpoint through `SurlServerOptions` members, and an agent sets it through `start_server`. Each then gets a token and calls the API with it, all in process.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16 (`oauth2-get-a-token-and-call-an-api` and its C# and agent twins). ADR-0211 (BL-2623) names the members and the `start_server` reach. BL-2627 added the options.

The member model is `SurlServerOptions.Cookies` for list items, and a typed property for a single value such as the lifetime (`TimeSpan`) and the path. Each is composed by `SurlServerArguments.Compose`. A client secret is never written to `Log`.

## Acceptance criteria

- [ ] The `SurlServerOptions` members ADR-0211 names exist with XML doc comments, each composed as its option (tests in `SurlServerArgumentsTests.cs`). A null or misused value is an `ArgumentException`.
- [ ] A test in `SurlServerTests.OAuth2.cs`, through the fake listener, does three things in order:
  - posts a client credentials request and gets a token;
  - fetches a file with that token;
  - after `ManualTimeProvider` passes the lifetime, is refused.
- [ ] A test in `StartServerToolTests.cs` starts a server with the options in `arguments` (or the fields ADR-0211 decided) and gets a token from it.
- [ ] `Application/Surl.Api/CLAUDE.md` names the members.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: members `OAuth2Clients`, `OAuth2PublicClients`, `OAuth2TokenPath`, `OAuth2TokenLifetime`, `OAuth2AllowPlainHttp` (a loosening that warns), as decision 7 lists; the test over the fake listener sets the plain-http loosening or a TLS fake.
- 2026-12-11: Backlog -> Doing.
