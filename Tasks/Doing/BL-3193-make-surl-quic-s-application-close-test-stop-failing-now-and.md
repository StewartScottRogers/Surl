---
id: BL-3193
title: Make Surl.Quic's application-close test stop failing now and then
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3193 — Make Surl.Quic's application-close test stop failing now and then

## Goal

`ServeAsync_ApplicationClosesWithItsCode_SendsItThenRefusesWritesReadsWhatCameAndEnds` in `Surl.Quic.UnitTests` passes every time.

## Context

Seen once on win-x64 in the whole fast suite on 2026-12-30 (BL-3179, at ee9b6e5e0): `Assert.IsInstanceOfType(writeAfterClose)` expected `OperationCanceledException` and got null. The same suite run again passed. Find whether the race is in the test or in the server.

## Acceptance criteria

- [ ] The cause is recorded in Notes, and the test passes 100 runs in a row without weakening what it asserts.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
