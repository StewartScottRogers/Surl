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
completed:
---
# BL-2208 — Count WebTransport DATAGRAM capsule payloads toward --max-filesize

## Goal

A session whose HTTP datagrams arrive as `DATAGRAM` capsules reaches `--max-filesize` as one whose datagrams arrive as QUIC `DATAGRAM` frames does.

## Context

Found by reading while working BL-2188 (2026-11-28); nothing was run, so show it with a failing test first. ADR-0117 decision 8 counts the payload the session receives on its streams and as HTTP datagrams. `WebTransportSession.QueueDatagramsAsync` calls `CountReceived`; the `WebTransportDatagramCapsule` case of `TakeCapsuleAsync` echoes the capsule without counting it. A `DATAGRAM` capsule carries an HTTP datagram (RFC 9297 section 3.5). BL-2207 changes the same type; ADR-0006 amendment 4's way of stalling a `CONNECT` stream sends `DATAGRAM` capsules, which this task makes count, so a test of that kind needs a limit above what it sends to stall. Stand-in: a test sets a small `--max-filesize` and sees `WT_CLOSE_SESSION` code 1 whichever way the datagrams travel.

## Acceptance criteria

- [ ] A test sends only `DATAGRAM` capsules past `--max-filesize` and reads `WT_CLOSE_SESSION` code 1 `session data limit reached`, then `FIN`.
- [ ] A test shows capsule and stream payload summed toward the one limit.
- [ ] A test shows `--max-filesize 0` closes no session for `DATAGRAM` capsules.
- [ ] The XML comments of `WebTransportSession` and the library's `CLAUDE.md` say what is counted, as the code does.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed while working BL-2188.
- 2026-11-29: Backlog -> Doing.
