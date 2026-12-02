---
id: BL-2264
title: List the Curl port's RST_STREAM after a digest 401 over HTTP/2 in Http2.md
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/CurlPort/Http2.md]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2264 — List the Curl port's RST_STREAM after a digest 401 over HTTP/2 in Http2.md

## Goal

`CurlPortBesideUpstreamCurlOverHttp2Tests.GetWithDigest_PriorKnowledge_IsServedOverHttp2` passes on win-x64 because `Documentation/Conformance/CurlPort/Http2.md` lists finding 2 for Windows too.

## Context

Found while working BL-2206 (2026-11-29) on Windows: the test fails with "A port defect Http2.md does not list ... the decoded request frames differ", the port sending the extra `RST_STREAM stream=1 00000005` of finding 2. It failed the same way on an unchanged copy of commit `2bb201ff7`, so BL-2206 did not cause it. Http2.md lists that finding for osx-arm64 and linux-x64 only, and says win-x64 agreed on 2026-11-16. Why Windows shows it now is not traced. The port is never evidence of what Surl should send (ADR-0003); this only records its difference (ADR-0089 decision 6).

## Acceptance criteria

- [x] `Documentation/Conformance/CurlPort/Http2.md` lists `GetWithDigest_PriorKnowledge_IsServedOverHttp2` with finding 2 where the test reads it for win-x64, and finding 2's text names win-x64 with the date measured.
- [x] `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=Integration&FullyQualifiedName~CurlPortBesideUpstreamCurlOverHttp2Tests"` passes on Windows in three runs in a row.

## Notes

- Measured 2026-11-29 on win-x64 at Surl commit `aa09d93a6`. Before the edit: 14 passed, 1 failed (this case), with the port's decoded frames showing `RST_STREAM stream=1 00000005` between the `SETTINGS` ack and the stream 3 `HEADERS`; upstream curl (`589C8E4D…2648`) sends no reset. After the edit: 15 of 15 passed in three runs in a row.
- Choice: the row went into the existing `### Findings (win-x64)` table, leaving the osx-arm64 and linux-x64 tables as they are. Why: it is the smallest change, and merging the three rows into the unscoped table would rewrite what BL-1625 and BL-1626 record.
- Also corrected two statements in Http2.md that the new row made untrue: the win-x64 table's introduction (it spoke of eight cases) and "What was measured" (all `http` cases agreeing is true of the 2026-11-05 and 2026-11-16 runs only).
- Why Windows differs now from 2026-11-16 is still not traced; the document says so.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. Http2.md lists finding 2 for win-x64; the Phase 7 HTTP/2 tests passed 15 of 15 in three runs in a row on Windows
