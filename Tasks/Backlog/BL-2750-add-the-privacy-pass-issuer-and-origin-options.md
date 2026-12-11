---
id: BL-2750
title: Add the Privacy Pass issuer and origin options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2749]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/PrivacyPassOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2750 — Add the Privacy Pass issuer and origin options

## Goal

`surl --privacy-pass-issuer ... --require-private-token /hello.txt --directory site http://127.0.0.1:8080/` (in ADR-0224's final names and grammar) serves the issuer and challenges `/hello.txt`. If the key is generated, the status line names its key ID.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. ADR-0224 (BL-2745) fixes the names, grammar, key source and refusals. BL-2748 and BL-2749 built the server side, and here the HTTP and HTTP/3 registrations receive it. A key file is read at start through `ReadStartFile` and classified in `CommandLinePathMembers.cs`. A private key is a secret, so its row has `ArgumentHoldsSecret`.

## Acceptance criteria

- [ ] `PrivacyPassOptionTests` covers each form and each refusal (a key that is not RSA-2048, an origin with no issuer key, a bad path), with exit codes and texts that never echo a key.
- [ ] With the options, the composed HTTP servers issue and challenge. Without them, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] Every path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
