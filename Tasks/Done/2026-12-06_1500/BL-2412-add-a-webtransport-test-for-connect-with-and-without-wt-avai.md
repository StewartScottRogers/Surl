---
id: BL-2412
title: Add a WebTransport test for CONNECT with and without WT-Available-Protocols (matrix row WTH3-3.3-1)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Documentation/Conformance/Extended/WebTransport.md]
requirement: FR-073
created: 2026-12-05
completed: 2026-12-05
---
# BL-2412 — Add a WebTransport test for CONNECT with and without WT-Available-Protocols (matrix row WTH3-3.3-1)

## Goal

A test proves what matrix row `WebTransport:WTH3-3.3-1` says about `WT-Available-Protocols`.

## Context

Found by the 2026-12-05 align-and-document audit. `Documentation/Conformance/Extended/
WebTransport.md` row `WebTransport:WTH3-3.3-1` says: "The server sends no `WT-Protocol`,
accepts a CONNECT with or without `WT-Available-Protocols`, and ignores a malformed one
(ADR-0117 decision 2)." Its only "Covered by" test is
`WebTransportConnectHandlerTests.ServeSessionAsync_ConnectToTheAcceptedPath_IsAnswered200AndTheStreamStaysOpen`
(`Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests/
WebTransportConnectHandlerTests.cs:20`). That test sends a CONNECT with no
`wt-available-protocols` field and asserts `200` with one field, so it proves "sends no
`WT-Protocol`" and "accepts a CONNECT without". `grep -i "available-protocols|wt-protocol"`
finds nothing in the WebTransport `.UnitTests` or `.UnitLibrary` sources: no test sends the
field, valid or malformed.

Add tests through `UnitTestWebTransport.ConnectAsync` (it takes extra header tuples, see
line 39 of the same file) for: a CONNECT with a well-formed `wt-available-protocols` is
answered `200` with no `wt-protocol` field; and one with a malformed value (not a
structured-field list) is answered the same way. If the code does something else, stop and
file it for `protocol-implementer`; do not change behaviour here.

## Acceptance criteria

- [x] A test sends `wt-available-protocols` with a well-formed value and asserts `200` and
      no `wt-protocol` field.
- [x] A test sends a malformed `wt-available-protocols` and asserts the same.
- [x] Row `WTH3-3.3-1` names both tests.
- [x] `dotnet test` on `Surl.Extended.Protocol.WebTransport.UnitTests` is green and the
      whole solution builds clean.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Three new WebTransportConnectHandlerTests prove WTH3-3.3-1; row names them
