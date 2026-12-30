---
id: BL-3083
title: Surface a throwing OnEvent callback in the log and on SurlServer
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3083 — Surface a throwing OnEvent callback in the log and on SurlServer

## Goal

A test author sees that an `OnEvent` callback threw, without having subscribed to `HookFailedEvent`.

## Context

`Application/Surl.Api/EventCallbackHook.cs` turns every exception into a `HookFailedEvent` (documented, ADR-0124) and
nothing else: it is not written to `SurlServerOptions.Log` and `StopAsync` and `StopFailure` do not report it, so a
failed assertion inside a callback leaves the test passing. Record the choice as an amendment to ADR-0124.

## Acceptance criteria

- [ ] A throwing callback writes a line to `SurlServerOptions.Log`, shown by a test.
- [ ] `SurlServer` exposes the callback failures even when `RecordExchanges` is off, shown by a test.
- [ ] ADR-0124 says so, and so does the `Surl.Api` documentation that describes `OnEvent`.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Api` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
