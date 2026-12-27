---
id: BL-3055
title: Make the silent HTTP/3 upload test independent of which side goes idle first
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp3LimitsTests.cs]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3055 — Make the silent HTTP/3 upload test independent of which side goes idle first

## Goal

`UpstreamCurlMeetsSurlHttp3LimitsTests.Upload_SilentPastIdleTimeout_IsDiscardedLeavingNoPartialUpload` gives the same answer every run.

## Context

- Seen while BL-3053 repeated the class on Windows: curl exited 55 (`ERR_IDLE_CLOSE`) instead of 28 in 3 of about 15 runs. The test asserts 28 on Windows only.
- The upload pauses past the idle timeout of 2 seconds. Whether curl notices its own idle timeout first, or sends again unanswered until `--max-time`, looks like a race on the client's side (RFC 9000, section 10.1). Find out; do not assume.

## Acceptance criteria

- [ ] The Notes say what decides between 28 and 55, from the pinned build's behaviour and source, and whether `surl` behaves as RFC 9000 section 10.1 says in both.
- [ ] The test proves the same behaviour of `surl` (the idle connection is discarded and no partial upload stays) and is deterministic, or accepts exactly the two measured outcomes, each with the evidence it must show.
- [ ] The test still fails when `surl` keeps the partial upload, shown once.
- [ ] The class passes 20 times in a row on this computer.

## Notes


## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
