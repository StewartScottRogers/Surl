---
id: BL-2887
title: Re-read draft-ietf-httpbis-resumable-upload-05 raw and record a ?1 creation as ADR-0221 says
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2887 — Re-read draft-ietf-httpbis-resumable-upload-05 raw and record a ?1 creation as ADR-0221 says

## Goal

A creation with `Upload-Complete: ?1` is recorded as ADR-0221 decides, judged against the raw draft text.

## Context

BL-2725 (e985461d5) built draft resumable uploads, interop version 6, in `HttpRequestAnswerer.DraftResumableUploads.cs`, and recorded ADR-0221 Amendment 1. It read draft-ietf-httpbis-resumable-upload-05 only through a fetch that paraphrases, and it left out the ADR's optimistic recording of a `?1` creation: a `?1` creation is stored as a plain `PUT` today. Amendment 1 also treats the draft's section 6 "true" for an incomplete append as a typo.

## Acceptance criteria

- [x] The draft is fetched raw from https://www.ietf.org/archive/id/draft-ietf-httpbis-resumable-upload-05.txt, its SHA-256 and the sections read are recorded in ADR-0221 (a new amendment or a log line), and any point where Amendment 1 disagrees with the raw text is corrected.
- [x] A `?1` creation is recorded as ADR-0221 decides, with a test that fails before the change.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports 100% line and branch, CA1502 at most 10.

## Notes

Raw draft SHA-256 DF9A63EC...4E3A, recorded in ADR-0221 Amendment 3 with the sections read. Amendment 1 agreed with the raw text except its "optimistic recording is not built" bullet; built now (UploadRecordingBody; a cut PUT with ?1 leaves a draft upload). Coverage Surl.Protocol.Http.UnitLibrary: line 100, branch 100, worst CRAP 10, 0 failing.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A ?1 PUT cut part way is recorded as a resumable draft upload; draft -05 re-read raw, ADR-0221 Amendment 3
