---
id: BL-2438
title: Close a WebTransport connection whose client offers SETTINGS_H3_DATAGRAM but no max_datagram_frame_size
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2438 — Close a WebTransport connection whose client offers SETTINGS_H3_DATAGRAM but no max_datagram_frame_size

## Goal

A WebTransport client that sends no QUIC `max_datagram_frame_size` (absent or 0) is refused `WT_REQUIREMENTS_NOT_MET`, as WTH3 3.1 requires, or the spec is shown not to require it.

## Context

Found by BL-2430 (matrix-assertion audit, 2026-12-05). WTH3-3.1-6 in `Documentation/Conformance/Extended/WebTransport.md` lists a non-zero `max_datagram_frame_size` among the client requirements whose absence closes the connection `WT_REQUIREMENTS_NOT_MET` (draft-ietf-webtrans-http3 section 3.1; RFC 9297 ties SETTINGS_H3_DATAGRAM to the QUIC parameter). `WebTransportConnectHandler.RefuseAsync` checks only SETTINGS_H3_DATAGRAM and SETTINGS_WT_ENABLED. BL-2430 pinned the present behaviour: `WebTransportConnectHandlerTests.ServeSessionAsync_ClientWithoutMaxDatagramFrameSize_IsAnswered200AndTheConnectionStaysOpen` and `..._ClientWithMaxDatagramFrameSizeZero_...` show a client with the parameter absent or 0 gets `200` and no close. Check the draft text, then either add the check (the handler needs the client's transport parameter from `Http3ExtendedConnectSession`/`Surl.Quic`) and change those two tests to expect the close, or record in an ADR why not. Production code is in scope here.

## Acceptance criteria

- [x] The draft's requirement is quoted in the task Notes or an ADR.
- [x] A client with max_datagram_frame_size absent or 0 has its connection closed WT_REQUIREMENTS_NOT_MET, proven by a test, and the two BL-2430 tests are updated, or an ADR records why not.
- [x] WTH3-3.1-6 in the matrix is re-worded to match.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

draft-ietf-webtrans-http3-16 section 3.1 (quoted in short pieces): "both the client and the server send a max_datagram_frame_size transport parameter with a value greater than 0"; "WebTransport over HTTP/3 requires support for HTTP/3 datagrams and the Capsule Protocol" (SETTINGS_H3_DATAGRAM = 1); if the settings or transport parameters lack a required value, "the server MUST treat all established and newly incoming WebTransport sessions as malformed"; "the client MAY close the HTTP/3 connection with a WT_REQUIREMENTS_NOT_MET error code to aid in debugging". RFC 9297 section 2.1.1 does not mention max_datagram_frame_size (it only forbids QUIC DATAGRAM frames before SETTINGS_H3_DATAGRAM is exchanged), so the parameter requirement is the draft's. Decision: the draft requires it, so the handler closes the connection WT_REQUIREMENTS_NOT_MET as it already does for the two HTTP/3 settings (ADR-0117 amendment 3). Built: `Http3ExtendedConnectSession.ClientMaxDatagramFrameSize`, `WebTransportConnectHandler.MeetsRequirements`; the now-unreachable "client takes no DATAGRAM frames" catch in `WebTransportSession` and its test were removed; the WebTransport tests' default clients now offer datagram frames.

## Log

- 2026-12-05: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Client without max_datagram_frame_size above 0 closed WT_REQUIREMENTS_NOT_MET; ADR-0117 amendment 3
