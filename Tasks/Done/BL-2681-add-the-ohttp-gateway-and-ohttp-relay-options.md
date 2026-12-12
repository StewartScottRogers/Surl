---
id: BL-2681
title: Add the --ohttp-gateway and --ohttp-relay options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2680]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ObliviousHttpOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2681 — Add the --ohttp-gateway and --ohttp-relay options

## Goal

`surl --ohttp-gateway /gateway http://127.0.0.1:8081/` runs a gateway in front of its own content, and `surl --ohttp-relay /relay=http://127.0.0.1:8081/gateway http://127.0.0.1:8080/` runs a relay in front of it. The options use ADR-0215's final names and grammar: also `--ohttp-key <file>` and `--ohttp-seed <n>`, which warns `warning: --ohttp-seed makes the Oblivious HTTP gateway key and every response nonce predictable`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) fixes the names, grammar, categories, any key-file option and the refusals. BL-2679 and BL-2680 built the server side.

A key-file option is read through `ReadStartFile` and classified in `CommandLinePathMembers.cs`. The gateway and relay go to the HTTP and HTTP/3 registrations with one line each, the relay with the composition's `IOriginConnector`.

## Acceptance criteria

- [x] `ObliviousHttpOptionTests` covers each option's valid forms and refusals, with exit codes and texts.
- [x] With the options, the composed HTTP servers get the gateway and the relay. Without them, they get neither, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] Every path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

- BL-2680 (ef7a94c76) built the relay as `ObliviousRelayEndpoint` on `HttpProtocolServer.ObliviousRelays`. Refuse at start a relay path equal to the gateway path on the same instance; the relay would forward to itself.

- 2026-12-12 (lane): Built. Options: --ohttp-gateway <path>, --ohttp-relay <path>=<http(s) URL> (repeatable, 16), --ohttp-key <file>, --ohttp-seed <n> (warns), plus --ohttp-relay-insecure (security category, warns; ADR-0215 amendment 3). Http3ProtocolServer gained ObliviousRelays. Not built: StartServerSafetyCheck loopback rule for --ohttp-relay (connector rule already confines; left to BL-2682). BL-2785 box 1 provable by ObliviousHttpOptionTests.RelayToAnHttpsGateway_IsAcceptedWithPort443ByDefault. Coverage measured: Cli 100/100, Composition 100/100, Protocol.Http 100/100, Mcp.UnitLibrary 100/100.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decisions 3, 4 and 7: the options are --ohttp-gateway <path> (one), --ohttp-relay <path>=<http URL> (up to 16), --ohttp-key <file> (64 hex digits; a path member) and --ohttp-seed <n> (warns); the key and seed need a gateway; categories http, security, testing; an https gateway URL is refused with exit 2.
- 2026-12-12: BL-2785 (ADR-0215 Amendment 2) lets the relay forward to an https gateway: an https URL in --ohttp-relay is no longer refused; build the endpoint with the composition's IOriginTlsConnector (ObliviousRelayEndpoint's second constructor), verifying the certificate. Any skip-verification switch is an explicit security-category option with a startup warning. BL-2785 waits on this task for its first box.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --ohttp-gateway, --ohttp-relay (http and https gateway URLs), --ohttp-key, --ohttp-seed and --ohttp-relay-insecure are parsed, composed onto the HTTP and HTTP/3 servers and in --aihelp facts
