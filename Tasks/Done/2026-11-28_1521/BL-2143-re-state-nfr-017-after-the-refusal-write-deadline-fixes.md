---
id: BL-2143
title: Re-state NFR-017 after the refusal write deadline fixes
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2148, BL-2159, BL-2138, BL-2139, BL-2140, BL-2141, BL-2142]
touches: [Documentation/Product/Requirements.md]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2143 — Re-state NFR-017 after the refusal write deadline fixes

## Goal

NFR-017 in `Documentation/Product/Requirements.md` states the target the decision records give and a status that names only checks that exist.

## Context

BL-2148 marked the row `Draft`: `ServingEngine` reset a refused connection whose refusal write threw, and no test held the one-second deadline for limit answers of the Redis, NATS, STOMP or MQTT 5 over TCP servers. BL-2159, BL-2139, BL-2140, BL-2141 and BL-2142 change that, and BL-2138 decides the NATS and STOMP slow-consumer deadline, which the target must name if it differs from one second. The section preamble allows `Enforced by` an existing gate, or `Draft` with what it waits on in brackets; a check across every server does not follow from per-server tests, so say what remains if nothing checks it. Stand-in: nothing to add; documentation only.

## Acceptance criteria

- [x] NFR-017's target agrees with ADR-0006 section 5 and its amendments, the slow-consumer deadline included.
- [x] NFR-017's status no longer says the engine resets a refused connection or that no test holds the deadline for Redis, NATS, STOMP or MQTT 5.
- [x] The status is `Enforced by` an existing gate, or `Draft` with what it waits on in brackets, and every test class it names exists.
- [x] The file's `Last updated` date is that of the change.

## Notes

- The row stays `Draft`: a read-only audit of the other servers (2026-11-28, nothing run) found limit
  refusals written under no one-second deadline. The gaps put in the row were then read in the code.
  SSH (BL-2186) is in doubt rather than shown. A row claiming every server holds the deadline would be false.
- Filed through `task-planner`: BL-2191 to BL-2186 (one fix per server library), BL-2187 (decide the FTP
  data-connection reset), BL-2188 (decide the deadline on QUIC; ADR-0117 decision 6 gives `--max-time` 5 s)
  and BL-2189 (re-state the row once they are done).
- Not filed: refusals that keep the connection open (HTTP/2 stream resets, the MCP `503`, datagram
  replies) and Gopher's no-bytes close, which writes no refusal to bound.
- The row was edited in the lane's session rather than by `align-and-document`: one table row. No `.cs`
  or project file changed. All six test classes the row names were found in the tree.
- `Last updated:` already read 2026-11-28, the day of this change.
- Gates: `dotnet build` 0 warnings, 0 errors. Full fast-test run: one failure,
  `StompServerConnectionTests.ServeAsync_ClientStillSendingAfterAnError_IsReadForOneSecondThenClosed`
  (30 s timeout), every other test project passed; the STOMP project then passed 216 of 216 three times.
  Intermittent and not from this change (documentation only); filed as BL-2190.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. NFR-017 states ADR-0006's one-second refusal write deadline and a Draft status naming real tests and the open tasks BL-2191 to BL-2189
