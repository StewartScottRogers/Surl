---
id: BL-2346
title: Correct the empty 404 and 416 statements and EmptyAnswer names in the HTTP server
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Documentation/Planning/Decisions/ADR-0133-how-surl-http-answers-range-and-stores-put-uploads.md]
requirement: none
created: 2026-12-03
completed:
---
# BL-2346 — Correct the empty 404 and 416 statements and EmptyAnswer names in the HTTP server

## Goal

The HTTP server's names, project notes and ADR-0133 say that its 404, 412 and 416 answers carry the ADR-0186 error text, not an empty body.

## Context

Found while doing BL-2344. All paths under `Protocols/Http/` unless noted.
- `Surl.Protocol.Http.UnitLibrary/CLAUDE.md` calls the share-refused and chosen-fault `404` "empty", and omits that a matching strong `ETag` in `If-Range` serves the range.
- `HttpRequestAnswerer.cs`: `EmptyAnswer`, `EmptyAnswerFields` and `EmptyAnswerBody` build answers that carry the ADR-0186 text for 4xx and 5xx.
- Tests `AnswerAsync_PathWhereNothingExists_IsAnEmpty404` and `AnswerAsync_AccountGrantedNothingGetsAFileInTheShare_IsTheEmpty404AMissingPathGets` assert that text. In `HttpRequestAnswererTests.Ranges.cs` the class summary omits the `ETag` form of `If-Range`, and the `an-etag` row means a non-matching tag.
- ADR-0133 decision 1.3 (416 with `Content-Length: 0`) is superseded by ADR-0186 without a note; the amendment to decision 1.5 still says "once BL-1449 lands".

## Acceptance criteria

- [ ] No name, comment or `CLAUDE.md` statement in the two HTTP projects calls an answer "empty" when it carries the ADR-0186 error text.
- [ ] The `If-Range` statements in `CLAUDE.md` and `HttpRequestAnswererTests.Ranges.cs` include the strong `ETag` form.
- [ ] ADR-0133 notes that ADR-0186 supersedes the empty 416 body and no longer says "once BL-1449 lands".
- [ ] `dotnet build` is clean and `dotnet test Protocols/Http/Surl.Protocol.Http.UnitTests` passes.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
