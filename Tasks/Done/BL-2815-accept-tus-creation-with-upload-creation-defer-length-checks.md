---
id: BL-2815
title: Accept tus creation-with-upload, creation-defer-length, checksum and concatenation
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2724]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2815 — Accept tus creation-with-upload, creation-defer-length, checksum and concatenation

## Goal

The tus extensions creation-with-upload, creation-defer-length, checksum (sha1) and concatenation are accepted and advertised in `Tus-Extension`.

## Context

Source: ADR-0221 (BL-2723), from item 13 of `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`. ADR-0221 decision 13. tus text read 2026-12-11: creation-with-upload needs `application/offset+octet-stream` and `Upload-Offset` in the response; `Upload-Defer-Length: 1` with `Upload-Length` set by a later `PATCH`; `Upload-Checksum` (`sha1` must be supported) with `400` for an unknown algorithm and `460` for a mismatch, the chunk discarded; `Upload-Concat` partial and final. Each extension is advertised only once built.

## Acceptance criteria

- [x] Each of the four extensions works as the tus text says, with specification-written tests, and appears in `Tus-Extension` and `Tus-Checksum-Algorithm` only then.
- [x] ADR-0221's decision 6 text is amended to match what was built.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in HttpRequestAnswerer.ResumableUploads.cs, TusChecksum.cs and the book (ResumableUploads: SetLength, Concatenate, partial uploads); ADR-0221 Amendment 2. Library measured 100% line, 100% branch, 0 failing members (Measure-CodeQuality -Library). Fast suite: 106 projects Passed, 0 failed.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 filed this task.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. tus creation-with-upload, creation-defer-length, checksum (sha1) and concatenation are built and advertised; ADR-0221 amendment 2
