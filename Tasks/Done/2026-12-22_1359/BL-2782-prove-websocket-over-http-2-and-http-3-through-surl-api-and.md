---
id: BL-2782
title: Prove WebSocket over HTTP/2 and HTTP/3 through Surl.Api and start_server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2781, BL-2769, BL-2881]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Serving.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/WebSocketExtendedConnectComposition.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/WebSocketExtendedConnectCompositionTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.WebSocketExtendedConnect.cs, Application/Surl.Api.UnitTests/LiveFakeConnection.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenUrl.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md, Foundation/Surl.Protocol.Abstractions.UnitTests/ListenUrlTests.cs, Foundation/Surl.Networking.UnitLibrary/TlsApplicationProtocols.cs, Foundation/Surl.Networking.UnitLibrary/CLAUDE.md, Foundation/Surl.Networking.UnitTests/TlsApplicationProtocolsTests.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3ProtocolServer.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3ApplicationProtocol.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md, Protocols/Http/Surl.Protocol.Http.UnitTests/Http3ProtocolServerTests.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/Http3TestClient.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2782 — Prove WebSocket over HTTP/2 and HTTP/3 through Surl.Api and start_server

## Goal

The composition routes a `ws`/`wss` listen URL, and an HTTP/3 listen URL, to the HTTP/2 and HTTP/3 WebSocket paths as ADR-0227 decides, with any opt-in ADR-0227 names. Tests prove each host reaches them.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) decides the routing. BL-2780 and BL-2781 built the server side. BL-2769 added the WebSocket members to `SurlServerOptions`. If ADR-0227 adds an opt-in, add its option, `SurlServerOptions` member and `CLAUDE.md` lines here, and put the touched files in this task's touches before starting.

## Acceptance criteria

- [x] A test in `SurlServerTests.WebSocketExtendedConnect.cs` opens a WebSocket by HTTP/2 extended CONNECT through the fake listener and echoes a message.
- [x] A test in `StartServerToolTests.cs` starts a `ws://` server, opens the WebSocket over HTTP/2 prior knowledge, and `get_exchanges` shows it.
- [x] HTTP/1.1 `Upgrade` still works on the same listen URL (a test).
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` describes the routing.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.
- [x] With `--ws-extended-connect h3` and an `https --http3` listener, a test opens a WebSocket over HTTP/3 and `get_events` shows `WebSocketOpenedEvent` with `HttpVersion` `3` (a test).

## Notes

ADR-0227 decisions 1 and 3: the option is BL-2881's. With `--ws-extended-connect h2` a `wss` listener offers ALPN `h2` then `http/1.1` and a `ws` listener detects the preface; without it nothing changes. With `h3`, composition registers `WebSocketHttp3ExtendedConnectHandler` in the `--http3` `https` listener's options and gives it the content store, accounts and WebSocket settings the `ws` listener uses.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by ADR-0227 (BL-2778).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: wss ALPN h2 via ListenUrl.OffersHttp2; HTTP/3 via Http3ProtocolServer.ExtendedConnectHandlerFactories filled by WebSocketExtendedConnectComposition (no new project references). Tests: Api (h2, h3, Upgrade), Mcp start_server (h2), Composition, Http, Networking, Abstractions.
- 2026-12-12: Doing -> Done. WebSocket opens over HTTP/2 and HTTP/3 extended CONNECT through Surl.Api and start_server under --ws-extended-connect h2/h3; wss offers ALPN h2; Upgrade unchanged
