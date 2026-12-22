---
id: BL-2638
title: Expose the OpenID Connect options to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2637, BL-2830, BL-2629]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.OpenIdConnect.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2638 — Expose the OpenID Connect options to the in-process hosts

## Goal

A .NET test and an agent can each start the provider with its signing key, redirect URIs and users, and run the code flow with PKCE, the device flow (approved through the store) and a refresh, all in process.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24. The `oauth2-get-a-token-and-call-an-api` C# and agent twins name the device grant and PKCE. ADR-0211 (BL-2623) names the members. BL-2637 added the options.

A key given in memory is read through `ApiTestSeams.StartFiles`, as `--key` is.

## Acceptance criteria

- [x] The `SurlServerOptions` members ADR-0211 names exist with XML doc comments, each composed as its option (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.OpenIdConnect.cs` runs, through the fake listener:
  - discovery;
  - the code flow with the RFC 7636 Appendix B verifier;
  - a device flow approved with `RunStoreOperationAsync`;
  - a refresh.
- [x] A test in `StartServerToolTests.cs` starts the provider with these options in `arguments`, approves a device code through `run_store_operation`, and gets tokens.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: members `OAuth2RedirectUris`, `OAuth2Users`, `OAuth2SigningKey` (a PEM string), `OAuth2Issuer`, `OAuth2TokenFormat`, `OAuth2RefreshLifetime`, `OAuth2AllowPlainPkce`, `OAuth2Seed`, as decision 7 lists.
- 2026-12-11: task-planner: depends on BL-2830, which composes the device authorization endpoint this task's device flow needs.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Lane: added OAuth2PublicClients (BL-2629 left it out) and the eight ADR-0211 members as SurlServerOptions; OAuth2SigningKey (PEM) reaches the parser as a fixed path answered from memory by a wrapped start-file reader. Surl.Api measured 100% line, 100% branch, max complexity 9, 0 failing members.
- 2026-12-11: Doing -> Done. OpenID Connect options exposed to Surl.Api and start_server; Surl.Api 100% line and branch
