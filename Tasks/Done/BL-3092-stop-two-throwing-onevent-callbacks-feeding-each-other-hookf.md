---
id: BL-3092
title: Stop two throwing OnEvent callbacks feeding each other HookFailedEvent without end
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3092 — Stop two throwing OnEvent callbacks feeding each other HookFailedEvent without end

## Goal

Callbacks that throw on `HookFailedEvent` cannot keep producing events without end.

## Context

Two `OnEvent` callbacks that each throw on the other's `HookFailedEvent` feed each other for ever, and since BL-3083
each round also writes a log line. See `Application/Surl.Api/EventCallbackHook.cs`. A callback must still be able to
observe another callback's failure once. Amend ADR-0124 with the rule.

## Acceptance criteria

- [x] A test with two such callbacks sees the failures stop after a bounded number, with a test-side timeout.
- [x] A callback that watches `HookFailedEvent` still receives another callback's failure.
- [x] ADR-0124 states the rule.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Api` reports no failing member.
- [x] The fast tests pass.

## Notes

The rule: a throw on a callback's `HookFailedEvent` (`h<n>`) is logged and listed but not published. An override's
failure (`f<n>`) is unaffected. Test: `Pump_TwoCallbacksThrowOnEachOthersFailure_EachReceivesItOnceAndNoMoreArePublished`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. throwing OnEvent callbacks can no longer feed each other HookFailedEvent; a throw on a callback's failure is logged and listed, not published
