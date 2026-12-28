---
id: BL-3065
title: Say in the HTTP/2 and HTTP/3 logs how every connection really ended
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: NFR-002
created: 2026-12-28
completed:
---
# BL-3065 — Say in the HTTP/2 and HTTP/3 logs how every connection really ended

## Goal

A tester who reads the log of an HTTP/2 or HTTP/3 exchange learns why the connection ended and whether surl's close was sent, in every case.

## Context

BL-3057 and BL-3060 made the notes true for most endings and left these, which their Notes name:

- HTTP/3: `CloseAsync` in `Surl.Quic` does not say whether it sent the close. A connection that ends between the server's look at `Ended` and the close is still noted as closed by surl.
- HTTP/2: a close for a limit that a shutdown cuts off notes only the farewell, not the limit. `Http2LimitCloseDeadlineTests.ServeAsync_ShutdownWhileTheLimitGoAwayIsStalled_ThrowsAfterTheFarewellDeadline` pins that today.
- HTTP/2: a connection error on a connection already given up may note nothing. Check first whether that can happen.

## Acceptance criteria

- [ ] The HTTP/3 server learns from the QUIC connection whether the close was sent, and notes only that. A test holds the connection's end between the look and the close.
- [ ] A limit close cut off by a shutdown notes the limit and what became of the close, as well as the farewell.
- [ ] The third case has a test and a note, or the Notes show why it cannot happen.
- [ ] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
