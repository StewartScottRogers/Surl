---
id: BL-2191
title: Bound the write of an HTTP/2 limit GOAWAY by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2191 — Bound the write of an HTTP/2 limit GOAWAY by one second

## Goal

An HTTP/2 connection ended for a limit gives up on its `GOAWAY` and completion of writes one second after the violation and then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Http2.UnitLibrary/Http2ConnectionServer.cs`, `EndAsync` first awaits `Task.WhenAll(answering)`, whose stream writes may be stalled, then writes a limit's error `GOAWAY` (ADR-0081 decision 5) and `CompleteWritesAsync` under `ConnectionToken`. `WriteFarewellAsync` (cancellation) is already bounded. HTTP, the HTTP proxy, gRPC and DoH use this class. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the wait for the streams, bytes queued ahead, the `GOAWAY` and the completion of writes (cut the wait off too: a TLS close_notify takes no token). The concurrent-stream `RST_STREAM` keeps the connection and is not part of this task. A client that closed (no error) is not a limit and behaves as now. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a header block past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same when the write that never completes is a stream's response queued ahead of the `GOAWAY`.
- [ ] The existing limit and error tests still send the same bytes and close as before.
- [ ] `dotnet build Protocols/Http/Surl.Http2.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
