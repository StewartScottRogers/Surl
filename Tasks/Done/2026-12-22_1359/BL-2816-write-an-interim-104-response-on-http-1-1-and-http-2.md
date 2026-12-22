---
id: BL-2816
title: Write an interim 104 response on HTTP/1.1 and HTTP/2
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2723]
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2816 — Write an interim 104 response on HTTP/1.1 and HTTP/2

## Goal

The HTTP/1.1 and HTTP/2 answer writers can write an interim (1xx) response before the final one, so the draft's `104 Upload Resumption Supported` can be sent.

## Context

Source: ADR-0221 (BL-2723), from item 13 of `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`. ADR-0221 decision 6. Establish first whether `Http1AnswerWriter` and `Http2StreamAnswerWriter` already write an interim response (`100 Continue` may). BL-2725 waits for this task for its `104` criterion (its `depends-on` names it).

## Acceptance criteria

- [x] A seam on the answer path writes zero or more interim responses (status and fields) before the final one, on HTTP/1.1 and on HTTP/2 (`HEADERS` without `END_STREAM`), and HTTP/3 where its writer allows (tests).
- [x] No existing answer changes.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the libraries stay at 100% line and branch coverage.

## Notes

BL-2816: `HttpAnswer.InterimResponses` (a list of `HttpInterimResponse`: status and fields) is written before the final head by `Http1AnswerWriter` (HTTP/1.1 requests only, RFC 9110 15.2), `Http2StreamAnswerWriter` (HEADERS, no END_STREAM) and `Http3StreamAnswerWriter`. The two latter writers live in Surl.Protocol.Http.UnitLibrary, which touches did not list. Measured with Measure-CodeQuality.ps1: Surl.HttpServing and Surl.Protocol.Http, 0 failing members (100% line and branch). Not measured against upstream curl; the bytes follow the 100 Continue head and RFC 9110/9113/9114.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 filed this task.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. HttpAnswer.InterimResponses writes interim 1xx responses (e.g. 104) before the final one on HTTP/1.1, HTTP/2 and HTTP/3
