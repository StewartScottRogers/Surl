---
id: BL-2674
title: Pin pinned upstream curl's requests carrying Available-Dictionary against surl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2671]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlFetchesDictionaryCompressedAnswersFromSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2674 — Pin pinned upstream curl's requests carrying Available-Dictionary against surl

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 doing two things against `surl --compression-dictionary`:
- fetching the dictionary (`-D` shows `Use-As-Dictionary`);
- fetching a page with `-H "Available-Dictionary: ..." -H "Accept-Encoding: dcb"`, and then `dcz`, receiving a body that starts with RFC 9842's header and decodes to the page.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4.

Oracle: the codings are judged by RFC 9842 (ADR-0210, ADR-0214). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-H`, `-D` and `-o`. It does not decode `dcb` or `dcz`, so it writes the encoded body as is, and the test decodes it with `BrotliDecoder` and `ZstdFrameDecoder`. Record with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlFetchesDictionaryCompressedAnswersFromSurlTests` holds the dictionary, `dcb` and `dcz` cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code (0), `Content-Encoding`, `Vary`, and the decoded body.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Integration tests pin pinned curl 8.21.0 fetching the dictionary and dcb/dcz pages from surl; decoded with Surl.Compression per RFC 9842
