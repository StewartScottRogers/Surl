---
id: BL-3082
title: Fail a pending event or exchange wait when the server stops
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api/ExchangeRecordSubscriber.cs, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3082 — Fail a pending event or exchange wait when the server stops

## Goal

A wait for an event or exchange on a stopped server fails with a clear exception instead of hanging.

## Context

`Application/Surl.Api/ExchangeRecordSubscriber.cs`: when the pump ends it sets `isPumpDone` and pulses the monitor, but
never completes `applied`, and `WaitForFirstAsync` waits only on `applied`. `WaitForEventAsync` and
`WaitForExchangeAsync` with an infinite timeout, or a manual `TimeProvider`, never return. A faulted pump does the same.
Found by an audit on 2026-12-30; not yet reproduced.

## Acceptance criteria

- [x] A test starts a wait with no timeout, stops the server, and sees the wait fail with an exception that says the server stopped.
- [x] A test starts a wait after `StopAsync`: it returns a match already recorded, and otherwise fails the same way.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Api` reports no failing member.
- [x] The fast tests pass.

## Notes

- Reproduced: the four new tests timed out before the fix. The pump now completes `applied` when it ends; a wait with no kept match then throws `ObjectDisposedException` (an `InvalidOperationException`, as other calls on a stopped server throw, and what `Surl.Mcp` already turns into a tool error). Coverage: 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A wait on a stopped server now fails with ObjectDisposedException saying the server stopped.
