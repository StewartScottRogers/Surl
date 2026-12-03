---
id: BL-2350
title: Decide and pin how surl answers a Range when If-Range is sent twice
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Documentation/Planning/Decisions/ADR-0133-how-surl-http-answers-range-and-stores-put-uploads.md]
requirement: none
created: 2026-12-03
completed:
---
# BL-2350 — Decide and pin how surl answers a Range when If-Range is sent twice

## Goal

The answer to a `GET` with a `Range` and two `If-Range` fields is decided, recorded in ADR-0133 and pinned by a test.

## Context

Found while doing BL-2346. `FieldValue` in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.cs` returns null for a field sent more than once, so `SelectedRanges` treats a doubled `If-Range` as absent and serves the range, even when neither value matches. Serving the whole file `200` is the cautious alternative (RFC 9110 section 13.1.5).

## Acceptance criteria

- [ ] ADR-0133 states the decision and why, marked "Decided by Claude under Stewart's delegation".
- [ ] A named test in `Surl.Protocol.Http.UnitTests` pins the status and body for a `GET` with a `Range` and two non-matching `If-Range` fields.
- [ ] The library `CLAUDE.md` `If-Range` statement matches the decided behaviour.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
