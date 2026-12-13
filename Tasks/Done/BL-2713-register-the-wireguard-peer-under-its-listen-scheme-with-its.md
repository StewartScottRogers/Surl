---
id: BL-2713
title: Register the WireGuard peer under its listen scheme with its wireguard --aihelp topic
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2712, BL-2690]
touches: [Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Cli.UnitLibrary/ExtendedSchemeDefaultPorts.cs, Application/Surl.Cli.UnitLibrary/HelpCategories.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpTopics.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Wireguard.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Wireguard.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2713 — Register the WireGuard peer under its listen scheme with its wireguard --aihelp topic

## Goal

`surl <wireguard scheme>://127.0.0.1:51820/ http://10.0.0.1:80/` (in ADR-0219's form) serves the peer on UDP and serves HTTP inside the tunnel. The scheme appears in `surl --version`'s `Extended:` line, and `surl --aihelp wireguard` describes it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) fixes the scheme, port, inner address map and topic. BL-2711 built the tunnel listener, and BL-2712 the options.

`SurlServerComposition.Start.cs` binds the inner listeners from the peer rather than from sockets. Registration, topic and peer-disclosure row are one task because the completeness tests fail the moment a scheme is registered without them (`RegisteredSchemes_AreEachClaimedByExactlyOneProtocolTopic`, `Topics_AreTheAdrsTopicsAndEachProtocolAddedInOrdinalOrder`, `PeerDisclosureCoverageTests`). This task depends on BL-2690 only because both edit the same shared registration and topic files; follow what BL-2690 did for MASQUE.

## Acceptance criteria

- [x] The server is registered in `ExtendedProtocolServers.cs`, with its scheme and port in `ExtendedSchemeDefaultPorts.cs` and a source column. With `SURL_EXTENSIONS=0`, the scheme is `UnsupportedProtocol` (1) (a test).
- [x] A composition test with the fake listener factory starts the peer and an inner `http` listen URL, handshakes with a test initiator, and fetches a file through the tunnel.
- [x] `HelpCategories` has the row with the scheme. `AiHelpProse.Wireguard.cs` holds the about text with ADR-0083 decision 8's sentence. `AiHelpExamples.Wireguard.cs` holds an example, and the topic list in `AiHelpTextTests` grows by `wireguard`.
- [x] `PeerDisclosureCoverageTests` names the server's peer-disclosure test class, which exists and passes.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

Registered `wireguard` in `ExtendedProtocolServers` (the instance's `WireGuardTunnelComposition`, read keys before the lock, key line, seed warning, `TunnelRoutingListenerFactory.Over` routing both MASQUE and WireGuard tunnels); port 51820; `wireguard` help category on all seven options; topic, prose, example (seeded, so its key line is pinned); fault shapes (`error` does not apply; `out-of-space` refused); peer-disclosure tests. Coverage measured with Measure-CodeQuality.ps1 for Composition, Cli, Cli.Help and WireGuard libraries: 100% line and branch, no failing member. `--wireguard-accept-any-peer` is read but refused at start (exit 2) until the peer serves it: filed as a follow-up.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: the scheme is wireguard, default port 51820, topic wireguard; by-address rule and public key line added; two criteria.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. WireGuard peer registered under wireguard with composition, routing, topic, example and peer-disclosure tests; accept-any-peer split to BL-2905
