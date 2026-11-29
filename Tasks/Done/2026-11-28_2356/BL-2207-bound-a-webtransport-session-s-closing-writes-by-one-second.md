---
id: BL-2207
title: Bound a WebTransport session's closing writes by one second, as ADR-0006 amendment 4 says
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md, Documentation/Planning/Decisions/ADR-0117-how-the-webtransport-server-answers-webtransport.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/WebTransport.md]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2207 — Bound a WebTransport session's closing writes by one second, as ADR-0006 amendment 4 says

## Goal

A client whose WebTransport `CONNECT` stream can take no more bytes holds neither a session's data-limit close, nor the exchange past `--max-time`, nor `surl`'s shutdown, for longer than ADR-0006 amendment 4 allows.

## Context

Filed by BL-2188. Read ADR-0006 amendment 4 (decisions 3 to 6 and "What a test sees") first. In `WebTransportSession`, `CloseForDataLimitAsync` and `CloseForShutdownAsync` write with `CancellationToken.None`; `ReadCapsulesAsync` runs `CloseForShutdownAsync` on any cancellation, a connection error included (`Http3ExtendedConnectSession.IsShuttingDown` tells them apart); the capsule echo, `SendCapsuleAsync` and `SendDrainAsync` write the `CONNECT` stream under tokens a close cancels. `QuicApplicationConnection.WriteAsync` does not serialize the writers of one stream and queues a large write in pieces, so two writers can interleave parts of frames: serialize every `CONNECT` stream write in the session. A write waiting for room throws `InvalidOperationException` once the stream is reset. `CloseForShutdownAsync` also logs `drained and closed for shutdown` at `--max-time`. Time comes from `ExchangeContext.TimeProvider`. Tests drive the server over `Surl.Http3.UnitTests`' in-memory client, linked in; if it cannot withhold stream credit, add `Protocols/Http/Surl.Http3.UnitTests` to `touches`. Judged by the specification (ADR-0083), never the Curl port. Stand-in: ADR-0006 amendment 4's table is what a test observes.

## Acceptance criteria

- [x] A test with a stalled `CONNECT` stream that passes `--max-filesize` shows no reset before one second on a fake `TimeProvider`, then the stream reset and stopped `H3_EXCESSIVE_LOAD`, a log note that the deadline passed, and the connection still open.
- [x] A test with a stalled `CONNECT` stream, cancelling the exchange token alone, shows no `CONNECTION_CLOSE` before six seconds, then `CONNECTION_CLOSE` `H3_NO_ERROR` with a log note that the deadline passed; a second test shows the same with `ShutdownToken` cancelled too.
- [x] A test whose echo write on the `CONNECT` stream is blocked part way, then passes the data limit and grants credit within one second, shows the client reading whole capsules, `WT_CLOSE_SESSION` after the echo, then `FIN`.
- [x] A test where a connection error cuts off a session outside shutdown shows the `CONNECTION_CLOSE` without the clock moving and no `server shutting down` capsule.
- [x] The log note of a close made for a cancelled exchange does not name shutdown as the cause when `ShutdownToken` is not cancelled, pinned by a test.
- [x] The library's `CLAUDE.md` and the XML comments of `WebTransportSession` describe the deadline, the serialized `CONNECT` stream writes and when nothing is written, as the code behaves.

## Notes

- Tests (in `WebTransportSessionTests.ClosingWrites.cs`), by criterion: 1
  `ServeStreamAsync_DataLimitWithAStalledConnectStream_...`; 2 and 5
  `ServeAsync_CancelledWithAStalledConnectStream_ClosesTheConnectionOneSecondAfterTheGrace` (data rows: exchange token
  alone, `ShutdownToken` too); 3 `ServeStreamAsync_DataLimitWhileAnEchoIsBlockedAndCreditComesInTime_...`; 4
  `ServeAsync_ConnectionErrorOutsideShutdown_ClosesTheConnectionAtOnceWithNoCapsule`. The ten session tests of the
  first pass failed against the previous `WebTransportSession` and pass now.
- Design: every capsule and FIN goes through the new `WebTransportConnectStreamWriter`. A caller that is cut off stops
  waiting but leaves its begun write running; only `Abandon` (deadline passed, FIN written, session over) cuts one off.
- The existing `Surl.Http3.UnitTests` client could withhold stream credit, so it was not changed.
- Added to `touches`: ADR-0006, ADR-0117 and the decisions README, for ADR-0006 amendment 5 (no task in `Doing` named
  them). Amendment 5, decided by Claude under Stewart's delegation: the FIN answering the client's own close has the
  one second too, else the server's half is reset `WT_SESSION_GONE`. Serializing the writes would otherwise have let a
  stalled flow-control capsule hold a closed session until `--max-time` (found by the code review).
- Added to `touches`: `Documentation/Conformance/Extended/WebTransport.md` (no task in `Doing` named it): row
  WTH3-6-2 now states amendment 5's reset, and WTH3-6-4 names an existing test in place of one that did not exist.
- A test that reads the last bytes of a connection that then closes must first open the congestion window:
  `CONNECTION_CLOSE` drops what is still held back ("written" means queued, amendment 4 decision 1).
- Pipeline: planning, tests and implementation were done in the lane session rather than by separate agents;
  `code-reviewer` reviewed the first pass and its must-fix and should-fix findings are fixed. Left as is: an abandoned
  write that later faults (stream reset, connection ended) is not observed, which is harmless. `conformance-auditor`
  was skipped: upstream curl does not speak `webtransport` (ADR-0083).
- Not changed (as before this task): a client that sends `WT_CLOSE_SESSION` and no FIN, then is cut off by a shutdown
  drain, still gets the server's `WT_CLOSE_SESSION` `server shutting down`.

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed by BL-2188 to build ADR-0006 amendment 4.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A stalled WebTransport CONNECT stream holds a data-limit close or the answer to the client's close for one second, and --max-time or shutdown for six; CONNECT stream writes are serialized and a connection error writes nothing.
