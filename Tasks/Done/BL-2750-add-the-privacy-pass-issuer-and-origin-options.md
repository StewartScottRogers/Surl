---
id: BL-2750
title: Add the Privacy Pass issuer and origin options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2749]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/PrivacyPassOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2750 — Add the Privacy Pass issuer and origin options

## Goal

`surl --privacy-pass-issuer ... --require-private-token /hello.txt --directory site http://127.0.0.1:8080/` (in ADR-0224's final names and grammar) serves the issuer and challenges `/hello.txt`. If the key is generated, the status line names its key ID.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. ADR-0224 (BL-2745) fixes the names, grammar, key source and refusals. BL-2748 and BL-2749 built the server side, and here the HTTP and HTTP/3 registrations receive it. A key file is read at start through `ReadStartFile` and classified in `CommandLinePathMembers.cs`. A private key is a secret, so its row has `ArgumentHoldsSecret`.

## Acceptance criteria

- [x] `PrivacyPassOptionTests` covers each form and each refusal (a key that is not RSA-2048, an origin with no issuer key, a bad path), with exit codes and texts that never echo a key.
- [x] With the options, the composed HTTP servers issue and challenge. Without them, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] Every path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [x] Each refusal of ADR-0224 decision 7 (an issuer path or key without an issuer, a key with a seed, a token key with an issuer, a required path without a key source, an overlapping or bad path, more than 64 paths) has a test with exit code and text, and `--privacy-pass-seed` writes ADR-0224's warning (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Measured 2026-12-12 with Measure-CodeQuality.ps1: Surl.Cli.UnitLibrary 100/100 (line/branch), Surl.Composition.UnitLibrary 100/100, Surl.Cli.Help.UnitLibrary 100/100, Surl.Mcp.UnitLibrary 100/100; no failing member, worst CRAP 10. Added beyond ADR-0224 decision 7: a --privacy-pass-token-key without --require-private-token is refused (it would do nothing). The key ID line is upper-case hexadecimal and goes to the status output after the Listening on lines.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): names and grammar are fixed in ADR-0224 decisions 2, 3 and 7: `--privacy-pass-issuer` (flag), `--privacy-pass-issuer-path`, `--privacy-pass-issuer-name`, `--privacy-pass-key <file>` (path member, `ArgumentHoldsSecret`), `--privacy-pass-token-key <file>` (path member), `--privacy-pass-seed <n>` (warns with the constant text in the ADR), `--require-private-token <path>` (repeatable, at most 64); refusals as listed there (exit 2, never echoing a key); the status line `privacy pass issuer key id <64 hex digits>` when the key is not from a file; `--privacy-pass-type` is reserved, not added here (BL-2812). Categories `auth`, `http` and, for the seed, `testing`.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Options built and composed on HTTP/1.x, HTTP/2 and HTTP/3; touches widened to Surl.Cli.Help and Surl.Composition.UnitTests.
- 2026-12-12: Doing -> Done. Privacy Pass issuer and origin options (--privacy-pass-*, --require-private-token) composed on HTTP/1.x, HTTP/2 and HTTP/3, with key ID line, seed warning, aihelp and tests at 100% coverage
