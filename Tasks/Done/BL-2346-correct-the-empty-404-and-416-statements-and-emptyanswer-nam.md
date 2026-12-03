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
completed: 2026-12-03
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

- [x] No name, comment or `CLAUDE.md` statement in the two HTTP projects calls an answer "empty" when it carries the ADR-0186 error text.
- [x] The `If-Range` statements in `CLAUDE.md` and `HttpRequestAnswererTests.Ranges.cs` include the strong `ETag` form.
- [x] ADR-0133 notes that ADR-0186 supersedes the empty 416 body and no longer says "once BL-1449 lands".
- [x] `dotnet build` is clean and `dotnet test Protocols/Http/Surl.Protocol.Http.UnitTests` passes.

## Notes

2026-12-03, no behaviour change:
- Renamed in `HttpRequestAnswerer`: `EmptyAnswer` to `NonRefusalErrorAnswer`, `EmptyAnswerFields` to
  `ErrorTextAnswerFields`, `EmptyAnswerBody` to `ErrorTextBody`.
- Renamed tests: `..._IsAnEmpty401With...` to `..._IsA401WithTheErrorTextAndEachChallengeAfterContentLength`;
  `..._IsAnEmpty404` to `..._IsA404WithTheErrorText`; `..._IsTheEmpty404AMissingPathGets` to
  `..._IsTheSame404AMissingPathGets`; `..._IsAnEmptyAnswerThatKeepsTheConnection` to
  `..._CarriesTheErrorTextsLengthAndKeepsTheConnection`; the two 412 tests
  `...CarriesDateServerAndZeroLengthAndNoBody` / `...Is412WithDateServerAndZeroLengthAndNoBody` to
  `...AndTheErrorText`.
- Corrected `HttpProtocolServer` remarks and comments (error bodies; the HTTP/2 connection-limit
  `503` is the one with `content-length: 0`; `ETag` in the `200` fields; `PUT` under
  `--allow-uploads`), the library `CLAUDE.md`, the `Ranges` test summary and display name, the
  fixtures `README.md` stdout cells that predated the BL-1467 re-recording, and ADR-0133.
- `dotnet build`: 0 warnings, 0 errors. HTTP unit tests: 863 passed, 0 failed, 0 skipped.
- Seen outside `touches`, not edited: `Surl.HttpServing.UnitLibrary/Http1RequestResponder.cs` (comment
  on `Refuse` says "an empty body"), `Surl.HttpServing.UnitLibrary/CLAUDE.md` (standard refusals
  "`Content-Length: 0`"), `Surl.Extended.Protocol.S3.UnitLibrary/CLAUDE.md` (standard refusal "each
  with an empty body"), the ADR-0133 row of `Documentation/Planning/Decisions/README.md` (`If-Range`
  without the `ETag` form), and ADR-0023's "`404 Not Found`, empty body" with no ADR-0186 note.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. The HTTP server's names, project notes and ADR-0133 say its 4xx answers carry the ADR-0186 error text
