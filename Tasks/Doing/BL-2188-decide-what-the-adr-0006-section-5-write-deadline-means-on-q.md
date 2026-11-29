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
completed:
---
# BL-2188 — Decide what the ADR-0006 section 5 write deadline means on QUIC

## Goal

ADR-0006 says what section 5's one-second write deadline means for a limit refusal on QUIC (HTTP/3, WebTransport and DNS over QUIC).

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. `WebTransportSession.CloseForDataLimitAsync` and `CloseForShutdownAsync` write with `CancellationToken.None`. ADR-0117 decision 6 gives `--max-time` the shutdown grace (`ServingEngine.DefaultShutdownGracePeriod`, 5 s), and ADR-0006's header does not list ADR-0117 as an amendment. `Http3ConnectionServer`'s `H3_EXCESSIVE_LOAD` close (`EndAsync`) and `DnsOverQuicConnectionServer`'s `DOQ_PROTOCOL_ERROR` close have no one-second timer; whether queueing a QUIC close can block is not known, so check `Surl.Quic` first. Decide by the standing rules and record it, marked "Decided by Claude under Stewart's delegation". Edit no code here. Stand-in: the record says what a test with a stalled QUIC client observes, and when.

## Acceptance criteria

- [ ] An ADR-0006 amendment, marked "Decided by Claude under Stewart's delegation", states the deadline for each of the WebTransport, HTTP/3 and DNS over QUIC limit closes, `--max-time` included.
- [ ] It states whether queueing a QUIC close or a stream write can block, naming the `Surl.Quic` type that shows it.
- [ ] ADR-0006's header lists the amendment and says how ADR-0117 decision 6 stands, and the decisions index is current.
- [ ] If code must change, the implementation tasks are filed, one library each, their IDs are in this task's Log, and BL-2189's `depends-on` lists them; otherwise the Log says no code changes.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
