---
id: BL-2597
title: Remove peer-reachable exception text from the HTTP-hosted servers: WebSocket, Socket.IO, SignalR, CoAP, MCP, HTTP/2, HTTP/3, HTTP and RTSP (PeerDisclosureSourceScan KnownHits)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2577]
touches: [Protocols/Http]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2597 — Remove peer-reachable exception text from the HTTP-hosted servers: WebSocket, Socket.IO, SignalR, CoAP, MCP, HTTP/2, HTTP/3, HTTP and RTSP (PeerDisclosureSourceScan KnownHits)

## Goal

None of the listed files can put exception text, an exception type or a stack trace into a byte sent to a peer, and the matching `KnownHits` rows of `PeerDisclosureSourceScanTests` are gone.

## Context

BL-2577 (ADR-0207 layer 1, NFR-019) found catch-variable uses of Message, GetType() and the like in: WebSocketExchange (close reason), SocketIoSession, SocketIoWebSocketTransport, SignalRHubSession, CoapMessageReader, McpServerRegistry, McpToolMethods (tool failure text), Http2StreamAnswerWriter, Http3StreamAnswerWriter, HttpRequestAnswerer and RtspRequestResponder. Each is either a real peer-bound write (fix: send a fixed surl-authored text and log the exception to the operator through the IExchangeLog) or goes only to the operator, such as a startup load error or a rethrow (fix: keep the text out of the scanned form, for example by wrapping with a fixed message, or by routing it through the log). The scan has no semantic model, so a hit on surl's own exception type, whose message surl wrote, is still resolved by one of those two rewrites. See `Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs`.

## Acceptance criteria

- [x] Each of the files above is decided: no peer-bound write holds exception text, type or stack trace, shown by a test in the library's .UnitTests that plants an exception message and checks the bytes the peer receives.
- [x] The rows of KnownHits naming this task are removed and PeerDisclosureSourceScanTests passes.
- [x] `dotnet build -warnaserror` is clean and the library's fast tests pass, coverage unchanged at 100%.

## Notes

Sites: only the MCP tool failure text (McpToolMethods) reached a peer; now fixed text, exception reported to the host (ADR-0103 amendment 9). WebSocketExchange's close reason never goes on the wire (a CLOSE carries the code only) and every other site reached the operator's log only; those now log through context.Log.Note and keep fixed text elsewhere. CoapMessageReader's private exception carries its sentence in a Fault property (log-only; no log is available in the static reader).

## Log

- 2026-12-10: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Peer-bound exception text removed from the HTTP-hosted servers; MCP tool failure answers fixed text; KnownHits rows gone
