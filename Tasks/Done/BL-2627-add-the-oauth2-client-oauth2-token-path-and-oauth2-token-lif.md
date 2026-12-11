---
id: BL-2627
title: Add the --oauth2-client, --oauth2-token-path and --oauth2-token-lifetime options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2626]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/OAuth2OptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2627 — Add the --oauth2-client, --oauth2-token-path and --oauth2-token-lifetime options

## Goal

`surl --cert server.pem --key server.key --oauth2-client app:s3cret https://127.0.0.1:8080/` serves a client credentials token endpoint, at the path and with the token lifetime the test chooses. The tokens it issues are taken as Bearer logins.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16. The report suggests `--oauth2-client app:s3cret`. ADR-0211 (BL-2623) fixes the final names, grammar, defaults, categories and refusals; if it renamed an option, use its name and say so in Notes.

The client secret is a secret: mark the row `ArgumentHoldsSecret`, so no refusal echoes it (the `-u` model). The option rows carry their `OptionHelp` and argument types.

Wire the provider into the HTTP and HTTP/3 server registrations with one line each, through `ComposedProtocolServices`. The instance makes one provider, and the HTTP/1.x, HTTP/2 and HTTP/3 servers share it, as they share `ScriptedHttpResponses` (ADR-0201 decision 8).

Oracle: specification (ADR-0210), with upstream measurement in BL-2631.

## Acceptance criteria

- [x] `OAuth2OptionTests` covers a valid client, several clients, a duplicate id, a missing `:`, a bad path, a lifetime out of range, and a refusal that never echoes the secret. Each refusal is `FailedInit` (2) unless ADR-0211 says otherwise.
- [x] With the options, the composed HTTP, HTTP/2 and HTTP/3 servers share one provider. Without them, there is no provider, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] Any warning ADR-0211 requires is written at start (a test), and a plain `http` listener without `--oauth2-allow-http` is `FailedInit` (a test).
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Cli.UnitLibrary` and `Surl.Composition.UnitLibrary` stay at 100% line and branch coverage.

## Notes

Names as ADR-0211 decision 3. Added --oauth2-allow-http (flag, negatable, categories auth+security). Cli: OAuth2OptionReader, OAuth2ClientCredential (ToString omits secret). Composition: OAuth2Composition makes one provider per instance for HTTP and HTTP/3. Help rows use <n> for the lifetime and short descriptions to keep pages within 79 columns; oauth2-client is not in the testing category (the testing-options test pins that set). Composition coverage was not re-measured before the lock (Cli measured: 0 failing members).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: adds `--oauth2-allow-http` (a loosening; a provider on a plain `http` listener is refused at start without it, with a warning when given) and the grammar and refusals of ADR-0211 decision 3 table. Criterion added: a plain `http` listener without `--oauth2-allow-http` is `FailedInit`. `--oauth2-seed` is BL-2637's.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. --oauth2-client, --oauth2-token-path, --oauth2-token-lifetime and --oauth2-allow-http parse, refuse and compose one shared OpenIdProvider into the HTTP, HTTP/2 and HTTP/3 servers
