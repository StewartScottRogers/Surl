---
id: BL-2778
title: Decide how surl serves WebSocket over HTTP/2 and HTTP/3 extended CONNECT
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2622, BL-2763]
touches: [Documentation/Planning/Decisions/ADR-0227-surl-serves-websocket-over-http2-and-http3-extended-connect.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2778 — Decide how surl serves WebSocket over HTTP/2 and HTTP/3 extended CONNECT

## Goal

ADR-0227 decides how the WebSocket server accepts a WebSocket opened by extended CONNECT over HTTP/2 (RFC 8441) and over HTTP/3 (RFC 9220). The client's `CONNECT` with `:protocol: websocket` is answered `200`, and the stream carries WebSocket frames, beside the HTTP/1.1 `Upgrade` the server serves today.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. Waiting on it: `ws-extended-connect-open-a-websocket-over-http2`.

What exists:
- `Surl.Protocol.Ws` speaks HTTP/1.1 only;
- `Surl.Http2` has no `SETTINGS_ENABLE_CONNECT_PROTOCOL`;
- `Surl.Http3` has `IHttp3ExtendedConnectHandler`, `Http3ExtendedConnect` and `Http3ExtendedConnectSession`, which WebTransport uses.

The ADR decides several things:
- whether `Surl.Protocol.Ws` references `Surl.Http2` and `Surl.Http3`, with ADR-0002 table rows if they are not allowed yet;
- how a `ws`/`wss` listener tells HTTP/2 from HTTP/1.1 (ALPN `h2` on `wss`, the prior-knowledge preface on `ws`);
- how an HTTP/3 listener reaches it;
- whether an opt-in is needed (defaults keep today's behaviour, so HTTP/1.1-only clients see no change).

It must fit ADR-0225's subprotocol seam, so a subprotocol works the same over every HTTP version.

Oracle: specification (ADR-0210):
- RFC 8441 sections 3 to 5 (`SETTINGS_ENABLE_CONNECT_PROTOCOL` = 0x8, the `:protocol` pseudo-header, `:scheme` and `:path`, `sec-websocket-version`, no `Sec-WebSocket-Key` or `Accept`, `200` instead of `101`);
- RFC 9220 (the same for HTTP/3);
- RFC 6455 for the frames.

Pinned upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778) opens WebSocket only by HTTP/1.1 `Upgrade` (curl's libcurl-ws page, read 2026-12-11), so no upstream run can pin this. `ws` is an original scheme, so the Curl port may never be its test client. Unit tests replay bytes written from the RFCs.

## Acceptance criteria

- [x] `ADR-0227-surl-serves-websocket-over-http2-and-http3-extended-connect.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the references (with ADR-0002 rows);
  - how each listen URL reaches the HTTP/2 and HTTP/3 paths;
  - the opt-in, if any;
  - the answers to a malformed extended CONNECT (RFC 8441 section 4's stream errors).
- [x] The ADR states what the event stream shows (the HTTP version a WebSocket was opened on), and that echo, subprotocols and faults behave the same over each version.
- [x] The ADR states that no upstream curl run is possible today and why, and that the tests are RFC-byte unit tests.
- [x] The ADR names the `SurlServerOptions` and `start_server` reach and the `websocket` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

ADR-0227 written. Upstream curl measured with the pinned static 8.21.0 build (HTTP2, HTTP3) and Record-CurlExchange.ps1 on 2026-12-12: `--http2` and `--http2-prior-knowledge` against `ws://` both send the HTTP/1.1 `GET` with `Upgrade: websocket`; no extended CONNECT. Tasks filed: BL-2881 (the option), BL-2880 (WebSocketOpenedEvent); BL-2779 to BL-2783 amended.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0227 decides WebSocket over HTTP/2 and HTTP/3 extended CONNECT; BL-2779 to BL-2783 amended, BL-2881 and BL-2880 filed
