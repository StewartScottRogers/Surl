---
id: BL-2393
title: Add tests for the WebTransport matrix rows no test covers
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Http/Surl.Http3.UnitTests, Documentation/Conformance/Extended/WebTransport.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2393 — Add tests for the WebTransport matrix rows no test covers

## Goal

Every row marked UNCOVERED in `Documentation/Conformance/Extended/WebTransport.md` has a test that proves it, named in its "Covered by" cell.

## Context

Found by BL-2386 (2026-12-04), which named a test in each "Covered by" cell and found these rows with none:
- `WebTransport:WTH3-3.1-3`: the server sends `max_datagram_frame_size` 65535. `WebTransportProtocolServer` sets `QuicServerConnectionOptions.MaxDatagramFrameSize`, but no WebTransport test asserts the composed options or the transport parameter sent.
- `WebTransport:WTH3-3.1-4`: the server sends an empty `reset_stream_at` parameter. Same gap for `ResetStreamAt = true`.
- `WebTransport:WTH3-4-1`: a datagram whose session ID is not a client bidirectional stream ID closes the connection `H3_ID_ERROR`. Only the stream-header cases are tested (`Http3ExtendedConnectTests`, `Http3ConnectionServerTests`).
- `WebTransport:RFC9220-3-1`: an extended CONNECT missing `:protocol`, `:scheme` or `:authority` is `H3_MESSAGE_ERROR`. Only a missing `:path` is tested (`Http3ExtendedConnectTests.ServeAsync_ExtendedConnectWithoutPath_ResetsTheStreamWithMessageError`).

Write the tests where the behaviour lives (`WebTransportProtocolServerTests` for the options, `Surl.Http3.UnitTests` for the others), then replace UNCOVERED in each cell.

## Acceptance criteria

- [x] A WebTransport server test asserts the transport parameters `max_datagram_frame_size` (65535) and `reset_stream_at` the server sends.
- [x] A `Surl.Http3` test proves a datagram naming a non-client-bidirectional session ID closes the connection `H3_ID_ERROR`.
- [x] `Surl.Http3` tests prove an extended CONNECT missing each of `:protocol`, `:scheme` and `:authority` is reset `H3_MESSAGE_ERROR`.
- [x] No row in `Documentation/Conformance/Extended/WebTransport.md` says UNCOVERED, and each test it names is found by `grep`.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Four WebTransport matrix rows now have named tests; no row UNCOVERED
