---
id: BL-2751
title: Expose the Privacy Pass issuer and origin to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2750, BL-2810]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.PrivacyPass.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2751 — Expose the Privacy Pass issuer and origin to the in-process hosts

## Goal

A .NET test turns on the issuer and origin with the `SurlServerOptions` members ADR-0224 names, and an agent turns them on through `start_server`'s `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18 ("and its C# and agent twins"). BL-2750 added the options. A key held in memory is passed through `ApiTestSeams.StartFiles`, as other key files are.

## Acceptance criteria

- [x] The members exist with XML doc comments, each composed as its option, and no private key is written to `Log` (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.PrivacyPass.cs` gets the challenge, has a token issued, redeems it through the fake listener, and is served.
- [x] A test in `StartServerToolTests.cs` starts with the options in `arguments`, and `get_exchanges` shows the challenge.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

Members: PrivacyPassIssuer, PrivacyPassIssuerPath, PrivacyPassIssuerName, PrivacyPassKey and PrivacyPassTokenKey (in-memory text via PrivacyPassArguments.ReadStartFileWithKeys), PrivacyPassSeed, RequirePrivateTokenPaths. MCP: no new StartServerSafetyCheck rule (key paths are already path members; the seed is not a path), recorded in ADR-0224's log. Surl.Api measured 100% line, 100% branch (Measure-CodeQuality -Library Surl.Api).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): the members are `PrivacyPassIssuer`, `PrivacyPassIssuerPath`, `PrivacyPassIssuerName`, `PrivacyPassKey`, `PrivacyPassTokenKey`, `PrivacyPassSeed` and `RequirePrivateTokenPaths`; the test reads the key with the `privacy-pass` store's `read_key` and mints a token with `mint_token` (BL-2810), so this task now depends on BL-2810.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Surl.Api exposes the Privacy Pass issuer and origin as typed SurlServerOptions members; challenge, token request, redemption once and replay proven through Surl.Api, and through start_server arguments
