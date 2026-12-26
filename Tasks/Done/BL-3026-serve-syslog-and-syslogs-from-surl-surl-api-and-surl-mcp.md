---
id: BL-3026
title: Serve syslog and syslogs from surl, Surl.Api and Surl.Mcp
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3024, BL-3025]
touches: [Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/SyslogTransportComposition.cs, Application/Surl.Composition.UnitLibrary/Surl.Composition.UnitLibrary.csproj, Application/Surl.Composition.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Api.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs, Application/Surl.Cli.UnitLibrary/HelpCategories.cs, Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Stores.cs]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3026 — Serve syslog and syslogs from surl, Surl.Api and Surl.Mcp

## Goal

`surl --allow-anonymous syslog://` receives over UDP and TCP on one port and `syslogs://` over TLS, from the command line, `Surl.Api` and `Surl.Mcp`, sharing the message bus the brokers use.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/7047e15b3979cc6e2471e53b26c2162e37a7a3f2/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow `DnsTransportComposition` for two transports on one listen URL. `SURL_EXTENSIONS=0` turns both schemes off.
- `syslog` without `--allow-anonymous` is refused at start, exit 2, naming the option. `syslogs` needs `--cert` or `--self-signed`, else exit 58; a client certificate `--cacert` verifies identifies the sender, and without one `--allow-anonymous` is needed there too.
- The scheme needs its `HelpCategories` row, topic paragraphs and an example (root `CLAUDE.md`).

## Acceptance criteria

- [x] Composition tests show both transports on one port, port 0 included, each transport alone, and every refusal with its exit code and message.
- [x] A `Surl.Api` test sends S2 over UDP, TCP and TLS on port 0 and reads it from the control endpoint's topic log and as an `mqtt5` subscriber.
- [x] The `--aihelp` completeness tests and `RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` pass with the syslog topic.
- [x] Each production library changed keeps 100% line and branch coverage.

## Notes
- 2026-12-26: ADR-0232 decisions 1 to 3 give the registrations (`MakesLogin` false; a datagram entry for `syslog`, a connection entry for `syslog` and `syslogs`) and the two exit 2 refusal texts. `syslogs` starts with `--cacert` or `--allow-anonymous`.
- 2026-12-26, from BL-3024: register `SyslogDatagramProtocolServer(bus)` for `syslog` and `SyslogConnectionProtocolServer(bus)` for `syslog` and `syslogs`. Both take only the shared `MessageBus`, which must be built whenever either scheme is listened on, with no broker needed. Faults and limits come from `ExchangeContext`.
- 2026-12-26, from BL-3024: the idle timeout, `--max-time` and shutdown were tested there only as a cancelled token. Add a test of the idle timeout through the real engine here.
- 2026-12-26, from BL-3025: the help says that no server answers syslog yet. Remove that from `ManualText.SyslogOptions.cs` and its test, from the `--syslog-transport` paragraph in `AiHelpProse.Messages.cs`, and "No server of this surl answers `syslogs` yet." from `AiHelpProse.Tls.cs`. The `syslog` help category needs `HelpCategories.cs` and `CommandLineOptions.cs`.
- 2026-12-26: `SyslogTransportComposition` sets `OnlyTransport` from `--syslog-transport` and refuses (2) after the 58 and host key checks. `Surl.Api` and `Surl.Mcp` needed no production change: they take the same command line. `syslog` has no login, so it is in `NothingToBound` (limit refusals) and `Checked` with its own `PeerDisclosureTests`. `SURL_EXTENSIONS=0` is tested in `CommandLineRunnerExtendedProtocolTests`.

- 2026-12-26: `SyslogMcpTests` shows `start_server` serving `syslog` and `read_log` showing the message. Whole fast suite green; 0 failing members for Composition, Cli and Cli.Help. BL-3027 still owns the live clients and the test names in the conformance matrix.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. surl, Surl.Api and surl-mcp serve syslog and syslogs; fast suite green, 0 failing members
