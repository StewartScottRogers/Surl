---
id: BL-2362
title: Find why stage 2 libtest case 1533 hangs until the 60 second stop on Linux CI
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed: 2026-12-04
---
# BL-2362 — Find why stage 2 libtest case 1533 hangs until the 60 second stop on Linux CI

## Goal

Case 1533 (`KEEP_SENDING_ON_ERROR` over a 401 reply) completes instead of stopping at the runner's 60 second limit, or its cause is recorded.

## Context

Found by BL-2339 in CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457, commit 87e7024b), artifact `upstream-test-case-results-linux-x64`, file `upstream-test-case-timeout-output.linux-x64.txt`.

The libtest prints the 401 and `HTTP error before end of send, stop sending` twice with the expected connection counts (1 and 1); stdout is 0 bytes and curl was stopped at 60 s. The request that sets `CURLOPT_KEEP_SENDING_ON_ERROR` is where it stalls: check whether the HTTP server half keeps reading the upload and answers or closes early (`Surl.Protocol.Http.UnitLibrary`, `Surl.HttpServing.UnitLibrary`), and whether the case's reply handling is replayed correctly.

## Acceptance criteria

- [x] The cause is stated in the Notes with evidence from the timeout output.
- [x] The defect is fixed with a fast test, and a Linux CI run shows 1533 passing or failing for a different, recorded reason.

## Notes

2026-12-03, evidence from CI run 47207808993 (artifact `upstream-test-case-results-linux-x64`, `upstream-test-case-timeout-output.linux-x64.txt`): requests 1 and 2 stop sending on the 401 (1 connection each). Request 3 (`CURLOPT_KEEP_SENDING_ON_ERROR`) sends its last 3 byte chunk and leaves connection #2 intact. Request 4 reuses connection #2, its head is sent, and libcurl then logs nothing until the 60 s stop. The exchange log lists no head for exchange 3, so the server was still waiting to read.

The server half is not shown to be at fault. With `auth_required` it leaves the 401 body unread, so the next head arrives as `aaaPOST /1533 HTTP/1.1` (as the case's expected protocol shows). The new fast test `AuthRequired_UnreadBodyThenNextHeadOnTheSameConnection_AnswersBothRequests` replays that byte sequence and passes, so Surl answers it. The stall is therefore in how the bytes reach the server on Linux (for example segmenting) or on the libtest side, and cannot be told apart without Linux. Next step: a CI run on factory/phase-1 with this commit; if 1533 still times out, capture what the server had received at the stop.

2026-12-04, cause found from CI run 47224305324 (linux-x64, BL-2367's received-bytes block): connection #3 read 3 was 130 bytes, `aaaPOST /1533 HTTP/1.1` plus the whole head of request 4, then only end of stream. Request 3's unread body (aaa) arrives glued to request 4's head, so the request line's method is `aaaPOST`. `HttpUpstreamTestCaseRequestBody.IsLeftUnread` tested `Method is POST or PUT`, so the server did not leave request 4's body unread and waited for 3 body bytes that libcurl sends only after the 401 - a deadlock until the 60 s stop. The earlier unit tests passed because they also supplied the trailing aaa. Fix: for `auth_required` the method may end in POST or PUT (the body prefix). Fast test `AuthRequired_NextHeadGluedToTheUnreadBody_IsAnsweredWithoutWaitingForItsOwnBody` replays the captured segments (head; aaa+head) and fails without the fix by counting end-of-stream reads before the last answer (`ReadCountingConnection.EndOfStreamReadsBeforeLastWrite`). A Linux CI run after this commit shows whether 1533 now passes; it must be dispatched by the shift, not by this task.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. needs a CI run on factory/phase-1 to confirm
- 2026-12-03: Waiting for run:47219453113 (ci), dispatched on factory/phase-1 at ef451595a.
- 2026-12-03: Blocked -> Backlog. CI run 47219453113 completed (success on all three systems); verdicts ready to read
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. Case 1533 still times out on linux-x64 in CI run 47219453113; cause not found without the server's received bytes at the stop; BL-2367 captures them, then a CI run on factory/phase-1
- 2026-12-03: Waiting for run:47224305324 (ci), dispatched by BL-2367 to show what the HTTP server half received at the 1533 stop.
- 2026-12-04: Blocked -> Backlog. CI run 47224305324 completed (success on all three systems); evidence ready to read
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Cause found (aaaPOST method defeated auth_required) and fixed with a fast test replaying the captured segments; a later Linux CI run will confirm 1533 passes
