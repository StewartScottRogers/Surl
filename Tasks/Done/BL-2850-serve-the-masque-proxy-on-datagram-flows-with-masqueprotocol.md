---
id: BL-2850
title: Serve the MASQUE proxy on datagram flows with MasqueProtocolServer and its certificate source
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2688]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueProtocolServer.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueServerCertificate.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests/MasqueProtocolServerTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2850 — Serve the MASQUE proxy on datagram flows with MasqueProtocolServer and its certificate source

## Goal

`Surl.Extended.Protocol.Masque` has a protocol server that `Surl.Composition` can register: `MasqueProtocolServer`. It takes a datagram flow, runs one QUIC connection on it with the server certificate, and hands the connection to `MasqueApplicationProtocol`, as `WebTransportProtocolServer` does for WebTransport.

## Context

- BL-2688 (Done) built the CONNECT-UDP handler, `MasqueApplicationProtocol` (an `IQuicApplicationProtocol`), in `Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary`. Nothing serves it on a flow yet, so the server is not reachable. BL-2688's Notes give "the protocol server wrapper with its certificate source" to BL-2690, but BL-2690's criteria do not name it. BL-2690's work is already composition, `--aihelp` and peer disclosure, so the wrapper is this task and BL-2690 depends on it.
- Model to copy: `Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary/WebTransportProtocolServer.cs` and `WebTransportServerCertificate.cs`, with their tests in `WebTransportProtocolServerTests.cs`. Specifically:
  - it implements `IGracefulCutDatagramProtocolServer`, `IDatagramRefusalWriter` and `IExchangeBytesRedactingServer`;
  - the constructor takes `IAuthenticationPolicy`, `Func<MasqueServerCertificate?>` (the composition makes the certificate after it builds its servers; `null` serves no flow), `IUdpOriginConnector` and the idle timeout;
  - `ServeAsync` builds `QuicServerConnectionOptions` with the chain, key, idle timeout, the head-timeout handshake limit, `DecryptedBytes`, and `MaxDatagramFrameSize = MasqueApplicationProtocol.MaxDatagramFrameSize` (ADR-0216 decision 1: 65535). It runs `QuicDatagramFlowServer`, with the same "stop before serving" cancellation;
  - `WriteRefusalAsync` sends `QuicConnectionRefusal`'s Initial;
  - `CreateRedactor` withholds `Proxy-Authorization` and the other `HttpWithheldHeaderNames` from request header blocks (ADR-0182).
- `Scheme` is `"masque"` (ADR-0216 decision 1). The URI templates are served under the listen URL's path: `MasqueApplicationProtocol`'s `pathPrefix` comes from `context.ListenUrl`, with empty or `/` meaning the root (ADR-0216 decision 1, "Templates").
- Stand-in: no new store. The tunnel events (`MasqueTunnelEvent`) and `LoginJudgedEvent` already come from `MasqueApplicationProtocol` through `context`. This task checks that they still reach the exchange's event stream when the server is driven through a flow. Faults are BL-2796's.
- Not in this task: registering the server in `ExtendedProtocolServers.cs`, its scheme's default port, the `--aihelp` topic, `SURL_EXTENSIONS=0` and the peer-disclosure test (BL-2690); CONNECT-IP (BL-2689); the in-process hosts (BL-2691).

## Acceptance criteria

- [x] `MasqueProtocolServerTests`: a QUIC client driven over an in-memory datagram flow completes the handshake with the server's certificate and agrees `h3`. Its CONNECT-UDP to `/.well-known/masque/udp/192.0.2.1/53/` gets `200` with `capsule-protocol: ?1`, and a datagram payload reaches the in-memory UDP connector and its reply comes back.
- [x] With a listen URL path `/p/`, the template is served under `/p/` and the bare `/.well-known/…` path is `404`. A certificate source that gives `null` answers no flow (tests).
- [x] The QUIC transport parameters the server sends hold `max_datagram_frame_size` 65535, and an idle flow is closed after the idle timeout on the manual clock (tests).
- [x] `WriteRefusalAsync` sends one Initial packet holding `CONNECTION_CLOSE` `CONNECTION_REFUSED` for a version 1 Initial, and nothing for any other first datagram. `CreateRedactor` withholds a `Proxy-Authorization` value from the decrypted-bytes notes (tests).
- [x] The library's `CLAUDE.md` lists `MasqueProtocolServer` and `MasqueServerCertificate`, and says registration is BL-2690.
- [x] `dotnet build Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests -warnaserror` is clean, the fast tests pass, no test needs `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Masque.UnitLibrary` reports 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. MasqueProtocolServer and MasqueServerCertificate serve MASQUE on datagram flows; Masque library 100% line and branch measured
