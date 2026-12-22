---
id: BL-2734
title: Add the ODoH target and proxy options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2733]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ObliviousDohOptionTests.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/DnsConnectionRoutingProtocolServer.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs, Application/Surl.Cli.UnitLibrary/ObliviousDohOptionReader.cs, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Composition.UnitLibrary/ObliviousDohComposition.cs, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2734 — Add the ODoH target and proxy options

## Goal

`surl --dns-transport https --self-signed --odoh-target --odoh-proxy --odoh-proxy-insecure --directory zones dns://127.0.0.1:0` serves the configs, the target and the proxy on the DNS-over-HTTPS listener, answered from the DNS zones.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) fixes the names, grammar, key source and refusals. BL-2732 and BL-2733 built the server side.

`DnsConnectionRoutingProtocolServer` routes the DoH path to the DNS handler today and must route the ODoH paths too. Turning the extended DNS server off (`SURL_EXTENSIONS=0`) makes these options a refusal. A key file option is classified in `CommandLinePathMembers.cs`.

## Acceptance criteria

- [x] `ObliviousDohOptionTests` covers the valid forms of `--odoh-target`, `--odoh-proxy`, `--odoh-key`, `--odoh-seed` and `--odoh-proxy-insecure` and each refusal (extensions off is `UnsupportedProtocol`; no `dns` listen URL serving `https`; key or seed without the target; insecure without the proxy; a bad key file), with exit codes and texts, and the two constant warnings of ADR-0222 decisions 4 and 7.
- [x] A composition test sends a sealed query to the proxy path of the composed HTTP listener and opens the zone's answer.
- [x] Any key file option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

The options are in ADR-0222 decision 6's words; touches widened to Surl.Cli.Help (the option rows, the dns prose, example and manual text) and the composition files. Measured by Measure-CodeQuality.ps1 -Library: Surl.Cli 100/100 (771 members, worst CRAP 10), Surl.Composition 100/100 (663, 10), Surl.Cli.Help 100/100 (239, 6), Surl.Mcp 100/100 (374, 8). The key file is read before the lock; a repeated --odoh-key or --odoh-seed is refused, a repeated flag is the same as once. A SurlServerCompositionSeams.CreateOriginTlsConnector seam lets a test script the proxy's https hop.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided: ODoH rides the DoH listener, not the HTTP listener; the goal example is corrected; options are --odoh-target, --odoh-proxy, --odoh-key, --odoh-seed, --odoh-proxy-insecure; criteria extended.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl serves the ODoH configs, target and proxy on the DoH listener with --odoh-target, --odoh-proxy, --odoh-key, --odoh-seed and --odoh-proxy-insecure
