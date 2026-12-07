---
id: BL-2367
title: Capture what the HTTP server half has received when case 1533 stops at 60 seconds on Linux
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed: 2026-12-04
---
# BL-2367 — Capture what the HTTP server half has received when case 1533 stops at 60 seconds on Linux

## Goal

When case 1533 times out on Linux, the timeout output lists the bytes (with segment boundaries and arrival order) the HTTP test-server half had received on each connection, so the stall can be placed in the server or in the libtest.

## Context

Follow-up to BL-2362. CI run 47219453113 (commit ef451595a) still records `test1533 fail timeout` on linux-x64 (passes nowhere else: skipped on macOS, not run on Windows). Request 4 on reused connection #2 sends its head and gets no answer. The exchange log only says `ConnectionClosed` (written when curl is killed), and unit tests replaying the exact segments (head; aaa; head; aaa) pass, so the received bytes at the stop are the missing evidence. Start in `UpstreamTestCaseTimeoutOutput` / `ReceivedBytesRecordingConnection` and `HttpUpstreamTestCaseServer`. Needs a CI run on factory/phase-1 afterwards.

## Acceptance criteria

- [x] The timeout output block of a timed-out HTTP case lists each connection's received bytes in arrival order with segment sizes (fast test).
- [x] A Linux CI run's artifact for 1533 shows them, and the cause is stated in the Notes or fixed.

## Notes

2026-12-04: CI run 47224305324 (linux-x64) timed out on 1533 and its output ends with the new received-bytes block. Connection #3 read 3 (130 bytes) was `aaaPOST /1533 HTTP/1.1` plus the rest of the head, then nothing: the server had the head of request 4 and was waiting to read a body that libcurl does not send until it has an answer. Cause and fix are filed under BL-2362.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Waiting for run:47224305324 (ci) dispatched on factory/phase-1 at da633401f.
- 2026-12-03: Doing -> Blocked. Waiting for run:47224305324 (ci)
- 2026-12-04: Blocked -> Backlog. CI run 47224305324 completed (success on all three systems); evidence ready to read
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Timeout output lists the server half's received bytes; run 47224305324 showed 1533 stalls on request 4's head read as aaaPOST
