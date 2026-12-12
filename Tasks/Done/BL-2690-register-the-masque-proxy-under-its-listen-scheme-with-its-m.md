---
id: BL-2690
title: Register the MASQUE proxy under its listen scheme with its masque --aihelp topic
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2689, BL-2686, BL-2850]
touches: [Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Cli.UnitLibrary/ExtendedSchemeDefaultPorts.cs, Application/Surl.Cli.UnitLibrary/HelpCategories.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpTopics.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Masque.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Masque.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2690 — Register the MASQUE proxy under its listen scheme with its masque --aihelp topic

## Goal

`surl --cert server.pem --key server.key <masque scheme>://127.0.0.1:4433/` serves the MASQUE proxy over HTTP/3. Its scheme appears in `surl --version`'s `Extended:` line, and `surl --aihelp masque` describes it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) fixes the scheme, port, topic and options. BL-2688 and BL-2689 built the server, and BL-2686 the outbound UDP.

Registration, the topic and the peer-disclosure row are one task because the completeness tests fail the moment a scheme is registered without them:
- `CommandLineRunnerAiHelpTests.RegisteredSchemes_AreEachClaimedByExactlyOneProtocolTopic`;
- `AiHelpTextTests.Topics_AreTheAdrsTopicsAndEachProtocolAddedInOrdinalOrder`;
- `AiHelpTextTests.Answer_EveryTopicAndTheOverview_HasItsAboutText`;
- `PeerDisclosureCoverageTests` (NFR-019, ADR-0207).

Follow the last extended server added, `Surl.Extended.Protocol.WebTransport`, step by step. Write the server's NFR-019 `PeerDisclosureTests` in its own test project, as the others did.

## Acceptance criteria

- [x] The server is registered in `ExtendedProtocolServers.cs` with the shared datagram seam and origin rules. Its scheme and port are in `ExtendedSchemeDefaultPorts.cs`, with the source column ADR-0083 decision 7 requires. With `SURL_EXTENSIONS=0`, the scheme is `UnsupportedProtocol` (1) (a test).
- [x] `HelpCategories` has the row with its scheme. `AiHelpProse.Masque.cs` holds the topic's about text, with the sentence "judged by its specification, not by upstream curl" that ADR-0083 decision 8 requires. `AiHelpExamples.Masque.cs` holds an example, and the pinned topic list in `AiHelpTextTests` grows by `masque`.
- [x] `PeerDisclosureCoverageTests` names the server's peer-disclosure test class, which exists and passes: no exception text, resolved address, account name or version reaches a peer, and every refusal body is empty (ADR-0216 decision 7).
- [x] `CommandLineRunnerAiHelpTests`, `AiHelpTextTests` and `AiHelpFactsTests` pass.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: scheme `masque`, default port 443, `--cert` and `--key` required, `--proxy-allow-origin` accepted with a `masque://` listen URL (BL-2797 adds `--masque-address` and `--masque-client-address`, and their topic text); the topic is `masque`.
- 2026-12-11: Depends on BL-2850, which builds MasqueProtocolServer and MasqueServerCertificate (the protocol server wrapper and certificate source BL-2688's Notes left to this task); this task registers that server in ExtendedProtocolServers.cs with services.QuicCertificate as WebTransport does.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. MASQUE proxy registered under masque with port 443, aihelp topic, peer-disclosure tests; coverage 100/100 measured
