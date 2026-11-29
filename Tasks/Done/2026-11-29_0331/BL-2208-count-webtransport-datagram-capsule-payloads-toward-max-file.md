---
id: BL-2208
title: Count WebTransport DATAGRAM capsule payloads toward --max-filesize
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2208 — Count WebTransport DATAGRAM capsule payloads toward --max-filesize

## Goal

A session whose HTTP datagrams arrive as `DATAGRAM` capsules reaches `--max-filesize` as one whose datagrams arrive as QUIC `DATAGRAM` frames does.

## Context

Found by reading while working BL-2188 (2026-11-28); nothing was run, so show it with a failing test first. ADR-0117 decision 8 counts the payload the session receives on its streams and as HTTP datagrams. `WebTransportSession.QueueDatagramsAsync` calls `CountReceived`; the `WebTransportDatagramCapsule` case of `TakeCapsuleAsync` echoes the capsule without counting it. A `DATAGRAM` capsule carries an HTTP datagram (RFC 9297 section 3.5). BL-2207 changes the same type; ADR-0006 amendment 4's way of stalling a `CONNECT` stream sends `DATAGRAM` capsules, which this task makes count, so a test of that kind needs a limit above what it sends to stall. Stand-in: a test sets a small `--max-filesize` and sees `WT_CLOSE_SESSION` code 1 whichever way the datagrams travel.

## Acceptance criteria

- [x] A test sends only `DATAGRAM` capsules past `--max-filesize` and reads `WT_CLOSE_SESSION` code 1 `session data limit reached`, then `FIN`.
- [x] A test shows capsule and stream payload summed toward the one limit.
- [x] A test shows `--max-filesize 0` closes no session for `DATAGRAM` capsules.
- [x] The XML comments of `WebTransportSession` and the library's `CLAUDE.md` say what is counted, as the code does.

## Notes

- Fix: the `WebTransportDatagramCapsule` case of `WebTransportSession.TakeCapsuleAsync` now calls `CountReceived` with the capsule's payload length before echoing it, so the capsule that reaches the limit is not echoed, as for streams and QUIC `DATAGRAM` frames.
- Only the payload counts, not the capsule's type and length. This applies ADR-0117 decision 8 ("received payload ... across its streams and datagrams") as written, so no ADR was added or amended. `WT_MAX_DATA` is unchanged: it counts stream payload only (WTH3 5.4).
- The two new limit tests failed before the fix (the capsules were echoed past the limit). The `--max-filesize 0` test passed before it, as nothing was counted.
- Tests: `ServeAsync_DatagramCapsulesPassMaxFilesize_CloseTheSessionWithCode1ThenFin`, `ServeAsync_StreamPayloadAndADatagramCapsuleTogetherReachMaxFilesize_CloseTheSessionWithCode1ThenFin`, `ServeAsync_MaxFilesizeZero_EchoesDatagramCapsulesWithoutClosingTheSession`.
- The four closing-write tests that stall the `CONNECT` stream and then pass a 4-byte limit now use a limit of the stall capsule's payload plus 4 (110004).
- Pipeline: a one-line change, so it was planned, tested, implemented and reviewed in the session, without the `/feature` agents. No upstream curl measurement: upstream curl has no `webtransport` scheme (ADR-0083).
- `verify`: build clean with 0 warnings, format check clean, fast tests 31303 passed, 0 failed, 3 skipped.

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed while working BL-2188.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. WebTransport DATAGRAM capsule payloads count toward --max-filesize, summed with stream payload and QUIC datagrams
