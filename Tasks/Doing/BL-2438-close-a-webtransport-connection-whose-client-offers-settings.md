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
completed:
---
# BL-2438 — Close a WebTransport connection whose client offers SETTINGS_H3_DATAGRAM but no max_datagram_frame_size

## Goal

A WebTransport client that sends no QUIC `max_datagram_frame_size` (absent or 0) is refused `WT_REQUIREMENTS_NOT_MET`, as WTH3 3.1 requires, or the spec is shown not to require it.

## Context

Found by BL-2430 (matrix-assertion audit, 2026-12-05). WTH3-3.1-6 in `Documentation/Conformance/Extended/WebTransport.md` lists a non-zero `max_datagram_frame_size` among the client requirements whose absence closes the connection `WT_REQUIREMENTS_NOT_MET` (draft-ietf-webtrans-http3 section 3.1; RFC 9297 ties SETTINGS_H3_DATAGRAM to the QUIC parameter). `WebTransportConnectHandler.RefuseAsync` checks only SETTINGS_H3_DATAGRAM and SETTINGS_WT_ENABLED. BL-2430 pinned the present behaviour: `WebTransportConnectHandlerTests.ServeSessionAsync_ClientWithoutMaxDatagramFrameSize_IsAnswered200AndTheConnectionStaysOpen` and `..._ClientWithMaxDatagramFrameSizeZero_...` show a client with the parameter absent or 0 gets `200` and no close. Check the draft text, then either add the check (the handler needs the client's transport parameter from `Http3ExtendedConnectSession`/`Surl.Quic`) and change those two tests to expect the close, or record in an ADR why not. Production code is in scope here.

## Acceptance criteria

- [ ] The draft's requirement is quoted in the task Notes or an ADR.
- [ ] A client with max_datagram_frame_size absent or 0 has its connection closed WT_REQUIREMENTS_NOT_MET, proven by a test, and the two BL-2430 tests are updated, or an ADR records why not.
- [ ] WTH3-3.1-6 in the matrix is re-worded to match.
- [ ] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-06: Backlog -> Doing.
