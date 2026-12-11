---
id: BL-2818
title: Cancel login-refusal delays at once when a server stops
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2808]
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2818 — Cancel login-refusal delays at once when a server stops

## Goal

Stopping a server ends an exchange that is waiting out a login-refusal delay at once, so dispose never waits real time for it on any clock.

## Context

BL-2808 (914916060) found that dispose hung when a server on a `ManualTimeProvider` had an exchange waiting out the 1 s login-refusal delay. The delay and the 5 s shutdown grace period both run on the injected clock. The fix ended the grace period on the system clock as well (`InFlightExchanges.WaitForAllAsync`, `.WaitAsync(gracePeriod, TimeProvider.System)`). That stops the hang, but a test suite that disposes such a server now waits 5 real seconds. That is also the only place `Surl.Core` reads the system clock, against the "time comes from the injected `TimeProvider`" rule.

A refusal delay is not useful work worth a grace period. Make the delay observe the serving engine's stop token, so stopping cancels it and the exchange closes. Then decide whether the system-clock bound is still needed, and record the decision in the task Notes. Keep it only as a backstop if some other injected-clock wait can still block a stop.

## Acceptance criteria

- [ ] A test stops a server on an untouched `ManualTimeProvider` while an exchange waits out the refusal delay. Dispose finishes in well under a second of real time (`[Timeout]` of a few seconds).
- [ ] `SurlServerTests.PlaintextAuthDispose.cs` and `SurlServerTests.OAuth2.cs` still pass.
- [ ] The task Notes say whether `TimeProvider.System` stays in `InFlightExchanges`, and why.
- [ ] `Surl.Core.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
