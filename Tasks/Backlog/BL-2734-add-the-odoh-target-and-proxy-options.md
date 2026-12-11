---
id: BL-2734
title: Add the ODoH target and proxy options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2733]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ObliviousDohOptionTests.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/DnsConnectionRoutingProtocolServer.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2734 — Add the ODoH target and proxy options

## Goal

`surl --directory site --odoh-target --odoh-proxy dns://127.0.0.1:5353/ http://127.0.0.1:8080/` (in ADR-0222's final names and grammar) serves the configs, the target and the proxy on the HTTP listener, answered from the DNS zones.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) fixes the names, grammar, key source and refusals. BL-2732 and BL-2733 built the server side.

`DnsConnectionRoutingProtocolServer` routes the DoH path to the DNS handler today and must route the ODoH paths too. Turning the extended DNS server off (`SURL_EXTENSIONS=0`) makes these options a refusal. A key file option is classified in `CommandLinePathMembers.cs`.

## Acceptance criteria

- [ ] `ObliviousDohOptionTests` covers the valid forms and each refusal (with extensions off, without a DNS listen URL, a bad key file), with exit codes and texts.
- [ ] A composition test sends a sealed query to the proxy path of the composed HTTP listener and opens the zone's answer.
- [ ] Any key file option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the options.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
