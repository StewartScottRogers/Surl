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
completed:
---
# BL-2264 — List the Curl port's RST_STREAM after a digest 401 over HTTP/2 in Http2.md

## Goal

`CurlPortBesideUpstreamCurlOverHttp2Tests.GetWithDigest_PriorKnowledge_IsServedOverHttp2` passes on win-x64 because `Documentation/Conformance/CurlPort/Http2.md` lists finding 2 for Windows too.

## Context

Found while working BL-2206 (2026-11-29) on Windows: the test fails with "A port defect Http2.md does not list ... the decoded request frames differ", the port sending the extra `RST_STREAM stream=1 00000005` of finding 2. It failed the same way on an unchanged copy of commit `2bb201ff7`, so BL-2206 did not cause it. Http2.md lists that finding for osx-arm64 and linux-x64 only, and says win-x64 agreed on 2026-11-16. Why Windows shows it now is not traced. The port is never evidence of what Surl should send (ADR-0003); this only records its difference (ADR-0089 decision 6).

## Acceptance criteria

- [ ] `Documentation/Conformance/CurlPort/Http2.md` lists `GetWithDigest_PriorKnowledge_IsServedOverHttp2` with finding 2 where the test reads it for win-x64, and finding 2's text names win-x64 with the date measured.
- [ ] `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=Integration&FullyQualifiedName~CurlPortBesideUpstreamCurlOverHttp2Tests"` passes on Windows in three runs in a row.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
