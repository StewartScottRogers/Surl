---
id: BL-3281
title: Find why the HTTP/2 stream-reset test still fails now and then after BL-3019
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary]
requirement: none
created: 2027-01-01
completed:
---
# BL-3281 — Find why the HTTP/2 stream-reset test still fails now and then after BL-3019

## Goal

ServeAsync_ClientResetsTheStream_HasTheBodyEndedEarlyByTheTimeTheTokenCancels passes however the threads run.

## Context

It failed once in a whole fast suite run on Windows (2027-01-01, BL-3275's integration): `handler.RequestEndedEarlyWhenCancelled` was null
at Http2ExtendedConnectTests.cs line 187, then passed three times alone. BL-3019 was meant to fix this.

## Acceptance criteria

- [ ] The cause is recorded, and the test cannot read the value before it is set.

## Notes

## Log

- 2027-01-01: Created.
