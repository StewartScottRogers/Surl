---
id: BL-2207
title: Bound a WebTransport session's closing writes by one second, as ADR-0006 amendment 4 says
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2207 — Bound a WebTransport session's closing writes by one second, as ADR-0006 amendment 4 says

## Goal

A client whose WebTransport `CONNECT` stream can take no more bytes holds neither a session's data-limit close, nor the exchange past `--max-time`, nor `surl`'s shutdown, for longer than ADR-0006 amendment 4 allows.

## Context

Filed by BL-2188. Read ADR-0006 amendment 4 (decisions 3 to 6 and "What a test sees") first. In `WebTransportSession`, `CloseForDataLimitAsync` and `CloseForShutdownAsync` write with `CancellationToken.None`; `ReadCapsulesAsync` runs `CloseForShutdownAsync` on any cancellation, a connection error included (`Http3ExtendedConnectSession.IsShuttingDown` tells them apart); the capsule echo, `SendCapsuleAsync` and `SendDrainAsync` write the `CONNECT` stream under tokens a close cancels. `QuicApplicationConnection.WriteAsync` does not serialize the writers of one stream and queues a large write in pieces, so two writers can interleave parts of frames: serialize every `CONNECT` stream write in the session. A write waiting for room throws `InvalidOperationException` once the stream is reset. `CloseForShutdownAsync` also logs `drained and closed for shutdown` at `--max-time`. Time comes from `ExchangeContext.TimeProvider`. Tests drive the server over `Surl.Http3.UnitTests`' in-memory client, linked in; if it cannot withhold stream credit, add `Protocols/Http/Surl.Http3.UnitTests` to `touches`. Judged by the specification (ADR-0083), never the Curl port. Stand-in: ADR-0006 amendment 4's table is what a test observes.

## Acceptance criteria

- [ ] A test with a stalled `CONNECT` stream that passes `--max-filesize` shows no reset before one second on a fake `TimeProvider`, then the stream reset and stopped `H3_EXCESSIVE_LOAD`, a log note that the deadline passed, and the connection still open.
- [ ] A test with a stalled `CONNECT` stream, cancelling the exchange token alone, shows no `CONNECTION_CLOSE` before six seconds, then `CONNECTION_CLOSE` `H3_NO_ERROR` with a log note that the deadline passed; a second test shows the same with `ShutdownToken` cancelled too.
- [ ] A test whose echo write on the `CONNECT` stream is blocked part way, then passes the data limit and grants credit within one second, shows the client reading whole capsules, `WT_CLOSE_SESSION` after the echo, then `FIN`.
- [ ] A test where a connection error cuts off a session outside shutdown shows the `CONNECTION_CLOSE` without the clock moving and no `server shutting down` capsule.
- [ ] The log note of a close made for a cancelled exchange does not name shutdown as the cause when `ShutdownToken` is not cancelled, pinned by a test.
- [ ] The library's `CLAUDE.md` and the XML comments of `WebTransportSession` describe the deadline, the serialized `CONNECT` stream writes and when nothing is written, as the code behaves.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed by BL-2188 to build ADR-0006 amendment 4.
- 2026-11-28: Backlog -> Doing.
