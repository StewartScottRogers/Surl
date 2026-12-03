---
id: BL-2352
title: Send no body when a malformed HEAD request is refused
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2352 — Send no body when a malformed HEAD request is refused

## Goal

A `HEAD` request refused for a malformed head gets the refusal's head and no body byte.

## Context

Found while doing BL-2349. ADR-0186 decision 3 says a `HEAD` answer never carries a body. In
`Protocols/Http/Surl.HttpServing.UnitLibrary/Http1RequestResponder.cs`, `RefuseMalformedHead` (a missing or repeated
`Host`, an invalid `Content-Length`) calls `StandardRefusal`, which passes `isHead: false` to `HttpErrorText.BodyOf`,
and `Http1AnswerWriter.SendRefusalAsync` writes any `HttpAnswerBody.Bytes`. So the text body follows a `HEAD` refusal.
A head that could not be read at all has no known method and keeps its body.

## Acceptance criteria

- [ ] A test in `Surl.HttpServing.UnitTests` sends a `HEAD` with two `Host` fields and reads a `400` whose `Content-Length` is that of the `GET` refusal, with no body byte.
- [ ] The same holds for a `HEAD` with an invalid `Content-Length`.
- [ ] A `GET` refused for the same reasons still carries the ADR-0186 text.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
