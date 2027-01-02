---
id: BL-3230
title: Wait for the subprotocol session before sending in the HTTP/3 STOP_SENDING test
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitTests/WsStreamClosedBeforeSendTests.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3230 — Wait for the subprotocol session before sending in the HTTP/3 STOP_SENDING test

## Goal

The HTTP/3 STOP_SENDING test sends only after the subprotocol session has started, so it no longer fails by timing.

## Context

CI on `master` (run 53092399950, ubuntu-latest) failed `WsStreamClosedBeforeSendTests.Http3_SendAfterTheClientsStopSending_IsNotTakenWholeAndTheSendingTaskDoesNotFault` with a `NullReferenceException`: the server sends its answer before it calls `StartSession`, and the test sent as soon as it saw the answer.

## Acceptance criteria

- [x] The test passes with the session start delayed by 500 ms, where it failed before the change.
- [x] The whole fast suite and the format check pass.

## Notes

Reproduced with a 500 ms delay before `StartSession` (same `NullReferenceException`), then passed under the same delay. Fast suite on a loaded machine: 108 of 109 test projects passed in one run; the other, WireGuard (untouched here), timed out there and passed 136 of 136 run alone (BL-3231).

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. The HTTP/3 STOP_SENDING test waits for the subprotocol session before sending
