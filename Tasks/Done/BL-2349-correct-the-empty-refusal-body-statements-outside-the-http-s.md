---
id: BL-2349
title: Correct the empty-refusal-body statements outside the HTTP server project
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Documentation/Planning/Decisions/README.md, Documentation/Planning/Decisions/ADR-0023-how-the-http-server-answers-a-file-system-failure.md]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2349 — Correct the empty-refusal-body statements outside the HTTP server project

## Goal

Comments, project notes and decision records outside the HTTP server project say that standard HTTP refusals carry the ADR-0186 error text.

## Context

Found while doing BL-2346. ADR-0186 and its Amendment 1 are the facts.
- `Protocols/Http/Surl.HttpServing.UnitLibrary/Http1RequestResponder.cs`: the comment on `Refuse` says "an empty body".
- `Protocols/Http/Surl.HttpServing.UnitLibrary/CLAUDE.md`: standard refusals are said to carry `Content-Length: 0`.
- `Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary/CLAUDE.md`: the standard `505`, `408` and `400` are each said to have an empty body.
- `Documentation/Planning/Decisions/README.md`, ADR-0133 row: the `If-Range` summary omits the strong `ETag` form (ADR-0184 decision 6).
- `ADR-0023`: "`404 Not Found`, empty body" has no ADR-0186 note.

## Acceptance criteria

- [x] The two library `CLAUDE.md` files and the `Refuse` comment describe the refusal bodies as the code sends them.
- [x] The ADR-0133 row of the decisions `README.md` includes the strong `ETag` form of `If-Range`.
- [x] ADR-0023 notes that ADR-0186 supersedes its empty 404 body.
- [x] `dotnet build` is clean.

## Notes

- Made the text edits in the session rather than through `align-and-document`: five small, known edits.
- Also corrected the same stale statement in the `IHttpHeadNotReadRefuser` XML remarks and in the ADR-0184 row of the
  decisions `README.md` (`412` empty). Both are inside `touches`.
- A refused malformed `HEAD` still sends the text body, against ADR-0186 decision 3; filed as BL-2352.
- Verify: build 0 warnings, format clean, fast tests 31913 passed, 0 failed, 3 skipped.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. Refusal-body statements corrected; BL-2352 filed for the HEAD refusal body.
