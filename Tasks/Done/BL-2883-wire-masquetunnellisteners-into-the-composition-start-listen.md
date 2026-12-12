---
id: BL-2883
title: Wire MasqueTunnelListeners into the composition: start listen URLs whose host is the MASQUE address through it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2800, BL-2797]
touches: [Application/Surl.Composition.UnitLibrary/Surl.Composition.UnitLibrary.csproj]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2883 — Wire MasqueTunnelListeners into the composition: start listen URLs whose host is the MASQUE address through it

## Goal

The composition starts a listen URL whose host is the MASQUE proxy address through MasqueTunnelListeners, so surl masque://0.0.0.0:4433/ http://10.78.0.1:80/ serves the HTTP server inside the CONNECT-IP tunnel.

## Context

BL-2800 built MasqueTunnelListeners (Surl.Extended.Protocol.Masque) and gave MasqueProtocolServer optional MasqueIpSettings and MasqueTunnelListeners parameters; nothing constructs them yet. After BL-2797 gives the options, Surl.Composition builds MasqueIpSettings from --masque-address and --masque-client-address, one MasqueTunnelListeners per instance sharing the TimeProvider, the identifier random and the TLS upgrader, passes both to MasqueProtocolServer, and routes a listen URL for which IsTunnelHost is true to it, every other through the socket factory (as BL-2713 does for the WireGuard peer). Name the files changed under touches when you pick it up.

## Acceptance criteria

- [x] A listen URL with the MASQUE address as host is bound through MasqueTunnelListeners and any other through the socket factory (a test).
- [x] The instance shares its stores between the loopback and the tunnel listen URLs (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

Files: Application/Surl.Composition.UnitLibrary (MasqueTunnelComposition, DeferredTlsStreamUpgrader, TunnelRoutingListenerFactory, ComposedServing, ComposedProtocolServices, ExtendedProtocolServers, SurlServerComposition.UnderTheLock/Serving), tests MasqueTunnelCompositionTests. Coverage measured: Surl.Composition.UnitLibrary 100 line / 100 branch; Surl.Cli.Help.UnitLibrary 100/100. The tunnel's allowed ranges stay the loopback default.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. listen URLs on the MASQUE address now bind inside the CONNECT-IP tunnel; others use the socket factory
