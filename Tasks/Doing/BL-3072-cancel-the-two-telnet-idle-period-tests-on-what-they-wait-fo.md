---
id: BL-3072
title: Cancel the two Telnet idle-period tests on what they wait for, not after 100 ms
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Terminal/Surl.Protocol.Telnet.UnitTests/TelnetUpstreamTestCaseRepliesTests.cs]
requirement: none
created: 2026-12-28
completed:
---
# BL-3072 — Cancel the two Telnet idle-period tests on what they wait for, not after 100 ms

## Goal

A slow machine cannot fail the two Telnet tests that cancel serving after 100 ms of real time.

## Context

Found by BL-3071. In `TelnetUpstreamTestCaseRepliesTests`, `ServeAsync_ClientSendsNothing_WaitsWithoutClosingForTheIdlePeriod` and
`ServeAsync_CancelledWhileWaitingForTheIdlePeriod_Throws` call `CancelAfter(100 ms)` before serving starts, then assert what was
written or received. A machine stalled for more than 100 ms cancels before those bytes are there.

## Acceptance criteria

- [ ] Both tests cancel only once the bytes they assert have been written or received, and assert the same bytes and exception as before.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
