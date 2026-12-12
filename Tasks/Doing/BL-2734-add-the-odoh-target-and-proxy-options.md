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

`surl --dns-transport https --self-signed --odoh-target --odoh-proxy --odoh-proxy-insecure --directory zones dns://127.0.0.1:0` serves the configs, the target and the proxy on the DNS-over-HTTPS listener, answered from the DNS zones.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) fixes the names, grammar, key source and refusals. BL-2732 and BL-2733 built the server side.

`DnsConnectionRoutingProtocolServer` routes the DoH path to the DNS handler today and must route the ODoH paths too. Turning the extended DNS server off (`SURL_EXTENSIONS=0`) makes these options a refusal. A key file option is classified in `CommandLinePathMembers.cs`.

## Acceptance criteria

- [ ] `ObliviousDohOptionTests` covers the valid forms of `--odoh-target`, `--odoh-proxy`, `--odoh-key`, `--odoh-seed` and `--odoh-proxy-insecure` and each refusal (extensions off is `UnsupportedProtocol`; no `dns` listen URL serving `https`; key or seed without the target; insecure without the proxy; a bad key file), with exit codes and texts, and the two constant warnings of ADR-0222 decisions 4 and 7.
- [ ] A composition test sends a sealed query to the proxy path of the composed HTTP listener and opens the zone's answer.
- [ ] Any key file option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the options.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided: ODoH rides the DoH listener, not the HTTP listener; the goal example is corrected; options are --odoh-target, --odoh-proxy, --odoh-key, --odoh-seed, --odoh-proxy-insecure; criteria extended.
- 2026-12-12: Backlog -> Doing.
