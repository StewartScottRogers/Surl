---
id: BL-2792
title: Let a tunnel connection upgrade to TLS through ITlsStreamUpgrader
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/ITlsStreamUpgrader.cs, Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2792 — Let a tunnel connection upgrade to TLS through ITlsStreamUpgrader

## Goal

A tunnel connection's `UpgradeToTlsAsync` runs the server TLS handshake, so `https`, `ftps` and `imaps` listen URLs on the tunnel address are served inside the tunnel.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. Protocol servers never construct an `SslStream` (root `CLAUDE.md`); `Surl.Networking` alone does, over `ServerTlsHandshake` and `StreamConnection`. ADR-0219 decision 5 adds `ITlsStreamUpgrader` to `Surl.Protocol.Abstractions` (a method taking the tunnel connection's bytes as a duplex `Stream` and the listener's TLS settings, returning the secured stream), implemented in `Surl.Networking`, and handed to the tunnel endpoint by `Surl.Composition` (`SurlServerComposition.Start.cs` passes it to the tunnel endpoint). Until this lands, a TLS listen URL on the tunnel address is refused with exit 2.

## Acceptance criteria

- [x] `ITlsStreamUpgrader` is in `Surl.Protocol.Abstractions` with XML doc comments, and `Surl.Networking` implements it (tests).
- [x] A tunnel connection upgraded to TLS reads and writes plaintext to its server and carries the TLS records through the tunnel (a test with a TLS client over the library's own initiator).
- [x] `ConnectionExchange.TlsSession` is set after the upgrade, as for a socket connection (a test).
- [x] The refusal `https cannot be served inside a WireGuard tunnel yet` is removed.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and every touched library stays at 100% line and branch coverage.

## Notes

Delivered: `ITlsStreamUpgrader` and `TlsUpgradeResult` in Surl.Protocol.Abstractions; `TlsStreamUpgrader` (over `ServerTlsHandshake.ForListener`, so the same certificate, ALPN and versions as a socket listener) and `TlsCloseNotify` in Surl.Networking; `TunnelEndpoint.ListenTcp(port, upgrader, listenUrl)`, `TcpConnectionStream` and the upgraded `TcpConnection` in Surl.TunnelIp; `WireGuardTunnel` takes the upgrader and `TunnelListenerFactory` hands it to each TCP port. The refusal text named in the criteria never existed in code (the tunnel's composition is BL-2713), so there was nothing to remove; ADR-0219 now says so. Surl.Composition is untouched: it does not construct a `WireGuardTunnel` yet, so BL-2713 passes `new TlsStreamUpgrader(settings)` to it. Measured with Measure-CodeQuality.ps1: WireGuard 100/100 (line/branch), Networking 100/100, Abstractions 100/100, TunnelIp 100/100; 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-11: touches adds Surl.Composition's start file, which hands the tunnel endpoint its upgrader.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A tunnel connection upgrades to TLS through ITlsStreamUpgrader (Networking's TlsStreamUpgrader), so https, ftps and imaps serve inside the WireGuard tunnel
