---
id: BL-2350
title: Decide and pin how surl answers a Range when If-Range is sent twice
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Documentation/Planning/Decisions/ADR-0133-how-surl-http-answers-range-and-stores-put-uploads.md, Application/Surl.Cli.UnitLibrary/AiHelpProse.cs]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2350 — Decide and pin how surl answers a Range when If-Range is sent twice

## Goal

The answer to a `GET` with a `Range` and two `If-Range` fields is decided, recorded in ADR-0133 and pinned by a test.

## Context

Found while doing BL-2346. `FieldValue` in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.cs` returns null for a field sent more than once, so `SelectedRanges` treats a doubled `If-Range` as absent and serves the range, even when neither value matches. Serving the whole file `200` is the cautious alternative (RFC 9110 section 13.1.5).

## Acceptance criteria

- [x] ADR-0133 states the decision and why, marked "Decided by Claude under Stewart's delegation".
- [x] A named test in `Surl.Protocol.Http.UnitTests` pins the status and body for a `GET` with a `Range` and two non-matching `If-Range` fields.
- [x] The library `CLAUDE.md` `If-Range` statement matches the decided behaviour.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- Decision (ADR-0133 Amendment 2): any doubled `If-Range` gets the whole file `200`, even when a value
  matches. `If-Range` holds one validator; the whole file is always a correct answer to a `GET`.
- Test: `AnswerAsync_GetWithARangeAndIfRangeSentTwice_IsA200WithTheWholeFile` (neither, one, both match),
  plus the recorded case `range-if-range-twice-200` (pinned curl 8.21.0). Both failed before the fix.
- `touches`: added `Application/Surl.Cli.UnitLibrary/AiHelpProse.cs`, whose `http` paragraph describes
  `If-Range` and must change with the behaviour (root `CLAUDE.md`). No task in `Doing` named it.
- Delivered in the session rather than through the `/feature` subagents: the change is a few lines.
- Verify: build 0 warnings, format check exit 0, 82 test assemblies passed. Integration tests not run:
  no network, file system or database code changed.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. A GET with a Range and If-Range sent twice is answered 200 with the whole file (ADR-0133 Amendment 2).
