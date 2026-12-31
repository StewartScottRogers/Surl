---
id: BL-3216
title: Find why the HTTP/3 GET comparison once reported a Surl defect
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Quic.UnitLibrary]
requirement: none
created: 2026-12-31
completed:
---
# BL-3216 — Find why the HTTP/3 GET comparison once reported a Surl defect

## Goal

`GetWithHttp3_File_IsServedOverHttp3NotTheTcpFallback` passes every time, or the cause of its failure is recorded and fixed.

## Context

Seen once on win-x64 while working BL-3214 (2026-12-31): a "Surl defect" verdict (exit 0, 17 bytes out), then passes on the next runs. It may be a real intermittent defect in `surl`'s HTTP/3. Judge with pinned upstream curl only; the Curl port is never evidence (ADR-0089).

## Acceptance criteria

- [ ] The cause is recorded in Notes and the test passes 100 runs in a row, without weakening what it asserts.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
