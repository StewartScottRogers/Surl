---
id: BL-3280
title: Stop StompSessionTests reading ClosedWith before the session has closed
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3280 — Stop StompSessionTests reading ClosedWith before the session has closed

## Goal

AMessageWhoseBodyIsNotUtf8_IsAnsweredErrorAndClosesInternalError passes however the threads run.

## Context

It failed once in a whole fast suite run on Windows (2027-01-01, BL-3275's integration): `Nullable object must have a value` at
StompSessionTests.cs line 283, then passed three times alone. The test waits for the ERROR frame to be sent and then reads
`harness.Sender.ClosedWith`, which the session sets after sending. Look for other tests in the file with the same wait.

## Acceptance criteria

- [ ] The test waits for the close, not only for the sent frame, before it reads ClosedWith.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-02: Backlog -> Doing.
