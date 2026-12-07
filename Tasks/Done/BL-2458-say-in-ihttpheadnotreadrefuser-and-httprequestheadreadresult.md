---
id: BL-2458
title: Say in IHttpHeadNotReadRefuser and HttpRequestHeadReadResult docs that a refused head may carry its request method
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary/IHttpHeadNotReadRefuser.cs, Protocols/Http/Surl.HttpMessage.UnitLibrary/HttpRequestHeadReadResult.cs]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2458 — Say in IHttpHeadNotReadRefuser and HttpRequestHeadReadResult docs that a refused head may carry its request method

## Goal

The XML doc comments of `IHttpHeadNotReadRefuser` and `HttpRequestHeadReadResult` are true
after BL-2448: a head refused for a malformed field line was read past its request line, and a
`HEAD` refused that way gets no body.

## Context

BL-2448 (commit 86d9fed2b) added `HttpRequestHeadReadResult.RequestMethod`, set by
`HttpRequestHeadLineReader` when a field line is malformed after the request line was read, and
`Http1RequestResponder.AnswerHeadNotReadAsync` now builds the standard refusal with
`isHead: requestMethod == "HEAD"` (ADR-0186 decision 3). Two doc comments did not follow:

- `Protocols/Http/Surl.HttpServing.UnitLibrary/IHttpHeadNotReadRefuser.cs:13-15` (remarks): the
  standard refusal is said always to carry `HttpErrorText`'s body; it carries none when the
  request line named `HEAD`.
- `IHttpHeadNotReadRefuser.cs:20-21` (`RefuseHeadNotRead` summary): "No request target was read,
  so the refusal can name none." For a malformed field line the request line, target included,
  was read; the refuser is simply not given it. Say that instead.
- `Protocols/Http/Surl.HttpMessage.UnitLibrary/HttpRequestHeadReadResult.cs:3-6` (class summary):
  "a request head, or the named reason there is none" - it now also carries the request line's
  method when the head failed after it.

No behaviour changes; the `HttpServing` CLAUDE.md (lines 17-21) is already right.

## Acceptance criteria

- [x] `IHttpHeadNotReadRefuser`'s remarks say the standard refusal has no body when the request
      line was read and named `HEAD` (ADR-0186 decision 3).
- [x] `RefuseHeadNotRead`'s summary no longer says no request target was read; it says the
      refuser is given no request target.
- [x] `HttpRequestHeadReadResult`'s class summary names `RequestMethod`.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

Found by the align-and-document audit of 2026-12-07 (changes since 2026-12-05).

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. IHttpHeadNotReadRefuser and HttpRequestHeadReadResult docs now say a refused head may carry its request method
