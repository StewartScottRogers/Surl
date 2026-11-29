---
id: BL-2188
title: Decide what the ADR-0006 section 5 write deadline means on QUIC
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2188 — Decide what the ADR-0006 section 5 write deadline means on QUIC

## Goal

ADR-0006 says what section 5's one-second write deadline means for a limit refusal on QUIC (HTTP/3, WebTransport and DNS over QUIC).

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. `WebTransportSession.CloseForDataLimitAsync` and `CloseForShutdownAsync` write with `CancellationToken.None`. ADR-0117 decision 6 gives `--max-time` the shutdown grace (`ServingEngine.DefaultShutdownGracePeriod`, 5 s), and ADR-0006's header does not list ADR-0117 as an amendment. `Http3ConnectionServer`'s `H3_EXCESSIVE_LOAD` close (`EndAsync`) and `DnsOverQuicConnectionServer`'s `DOQ_PROTOCOL_ERROR` close have no one-second timer; whether queueing a QUIC close can block is not known, so check `Surl.Quic` first. Decide by the standing rules and record it, marked "Decided by Claude under Stewart's delegation". Edit no code here. Stand-in: the record says what a test with a stalled QUIC client observes, and when.

## Acceptance criteria

- [x] An ADR-0006 amendment, marked "Decided by Claude under Stewart's delegation", states the deadline for each of the WebTransport, HTTP/3 and DNS over QUIC limit closes, `--max-time` included.
- [x] It states whether queueing a QUIC close or a stream write can block, naming the `Surl.Quic` type that shows it.
- [x] ADR-0006's header lists the amendment and says how ADR-0117 decision 6 stands, and the decisions index is current.
- [x] If code must change, the implementation tasks are filed, one library each, their IDs are in this task's Log, and BL-2189's `depends-on` lists them; otherwise the Log says no code changes.

## Notes

Decision (2026-11-28, ADR-0006 amendment 4, decided by Claude under Stewart's delegation; from reading the
code, nothing run):

- On QUIC the one second bounds queueing, not delivery. `QuicApplicationConnection.CloseAsync` and resets never
  wait on the client; `WriteAsync` with data does, once a stream would hold more than `MaxUnsentLength` (65536)
  bytes not yet sent. So the HTTP/3 and DNS over QUIC limit closes need no timer and no code change.
- WebTransport: the data limit's `WT_CLOSE_SESSION` has one second from the violation, then the `CONNECT` stream
  is reset `H3_EXCESSIVE_LOAD`. `--max-time` keeps ADR-0117 decision 6's five-second drain (it lets a test
  exercise draining against a running server), and the second follows it. A connection error writes nothing on a
  session. Writes already begun on the `CONNECT` stream finish within the second, never cut part way.
- Code to change: `Surl.Extended.Protocol.WebTransport` only (BL-2207).
- Context correction: the WebTransport grace is `WebTransportApplicationProtocol.ShutdownGrace` (5 s), not
  `ServingEngine.DefaultShutdownGracePeriod`.
- The `align-and-document` agent wrote the amendment; the session checked `QuicApplicationConnection`,
  `QuicServerConnection.Close`, `Http3ConnectionServer`, `DnsOverQuicConnectionServer` and `WebTransportSession`
  against it. Only documents changed; `dotnet build` was clean and the fast tests passed (31191, 3 skipped).
- Also filed from reading, outside this decision: BL-2208 (`DATAGRAM` capsules are not counted toward
  `--max-filesize`) and BL-2209 (a QUIC closing period appears to lengthen `surl`'s shutdown). Interleaved
  writers on the `CONNECT` stream are covered by BL-2207. The session filed them with the board script.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Filed BL-2207 to build ADR-0006 amendment 4 and added it to BL-2189's depends-on; also filed BL-2208 and BL-2209.
- 2026-11-28: Doing -> Done. ADR-0006 amendment 4 says the one-second write deadline on QUIC bounds queueing, which limit closes have it, and BL-2207 builds the WebTransport part
