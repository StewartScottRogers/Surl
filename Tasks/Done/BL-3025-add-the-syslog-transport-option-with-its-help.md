---
id: BL-3025
title: Add the --syslog-transport option with its help
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3022]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/OptionArgumentReader.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitTests/SyslogTransportOptionTests.cs, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Mcp.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenUrl.cs, Application/Surl.Cli.UnitLibrary/ExtendedSchemeDefaultPorts.cs, Application/Surl.Cli.UnitLibrary/ConfiguredFaultReader.cs, Application/Surl.Cli.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary/TlsSchemes.cs, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3025 — Add the --syslog-transport option with its help

## Goal

`--syslog-transport <list>` reads `udp` and `tcp`, by default both, as `--dns-transport` reads its list, and the listen URL knows the ports of `syslog` (514) and `syslogs` (6514).

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/7047e15b3979cc6e2471e53b26c2162e37a7a3f2/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow `--dns-transport`: `OptionArgumentReader.DnsTransports`, `DnsTransportOptionTests`, `ManualText.DnsOptions.cs`. The root `CLAUDE.md` lists what an option needs for `--aihelp`.
- `syslogs://` is always TLS, and the option does not change it.

## Acceptance criteria

- [x] `SyslogTransportOptionTests` cover each word, the default, letter case, and an empty, repeated or unknown word, with the same exit code as `--dns-transport`.
- [x] The `Surl.Cli.Help.UnitTests` completeness tests pass with the option listed.
- [x] Tests show the default ports 514 and 6514.

## Notes
- 2026-12-26: ADR-0232 decisions 2 and 9: also add `syslogs` to `TlsSchemes`, both schemes to `ExtendedSchemeDefaultPorts`, and `error` and `refuse-login` to the kinds `ConfiguredFaultReader` refuses for `syslog` and `syslogs`, with tests. If a completeness test needs the server first, leave that part to BL-3026 and say so here.
- 2026-12-26: Built. No syslog server is registered yet, so `surl syslog://` and `syslogs://` exit 1 (checked by
  running it), and the manual and `--aihelp` say so. BL-3026 must remove those sentences: `ManualText.SyslogOptions.cs`
  and its test, the `--syslog-transport` paragraph in `AiHelpProse.Messages.cs`, and "No server of this surl answers
  `syslogs` yet." in `AiHelpProse.Tls.cs`.
- The option is listed in the `messages` category. The `syslog` help category needs a registered server, so it is
  BL-3026's: its `touches` lack `Application/Surl.Cli.UnitLibrary/HelpCategories.cs` and `CommandLineOptions.cs`.
- Nothing from the ADR note was left to BL-3026. `syslog` and `syslogs` have no fault reply shape, on purpose.
- Coverage, line and branch 100%, 0 failing members: Surl.Cli, Surl.Cli.Help, Surl.Mcp, Surl.Protocol.Abstractions.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. --syslog-transport reads udp and tcp; syslog is port 514 and syslogs 6514
