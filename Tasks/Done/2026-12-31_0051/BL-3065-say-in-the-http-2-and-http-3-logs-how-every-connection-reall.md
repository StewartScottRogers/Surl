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
completed: 2026-12-28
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

- [x] The HTTP/3 server learns from the QUIC connection whether the close was sent, and notes only that. A test holds the connection's end between the look and the close.
- [x] A limit close cut off by a shutdown notes the limit and what became of the close, as well as the farewell.
- [x] The third case has a test and a note, or the Notes show why it cannot happen.
- [x] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

- `QuicApplicationConnection.CloseAsync` now answers whether that call sent `CONNECTION_CLOSE`, asked under the lock the send takes. The other callers (the flow loop, DNS over QUIC) ignore the answer. The HTTP/3 server no longer looks at `Ended` to word a note.
- HTTP/3, not sent: `<reason>; the connection ended before the server could close it with <code>.`, or `... the connection failed ...` when the send throws; at shutdown `The exchange was cancelled; sent GOAWAY <id>, and the connection ended (or failed) before the server could close it.`; on a connection already ended at the cancellation `The exchange was cancelled after the connection had ended; the server sent nothing more.` (it logged nothing before).
- HTTP/2, limit close cut off by the cancellation: `<reason>; the exchange was cancelled before it was closed with GOAWAY <code>.`, then the farewell's note.
- The third case can happen: a connection error is read while a limit's refusal is stalled, and the refusal's deadline then gives the connection up. It noted nothing, for a limit too. Now: `<reason>; a limit's refusal missed its write deadline and the connection was given up, so no GOAWAY <code> was sent.`
- The new HTTP/3 tests end the connection while a test flow holds the server's loop in its receive, so `Ended` is still not cancelled.
- Left, filed as BL-3068: HTTP/3 notes nothing when the client closes or the idle timeout discards a connection with no error and no cancellation.
## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The HTTP/2 and HTTP/3 logs say why each connection ended and whether surl's close was sent.
