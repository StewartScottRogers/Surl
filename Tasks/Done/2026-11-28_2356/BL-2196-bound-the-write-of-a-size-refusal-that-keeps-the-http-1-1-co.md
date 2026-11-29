---
id: BL-2196
title: Bound the write of a size refusal that keeps the HTTP/1.1 connection open
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2196 — Bound the write of a size refusal that keeps the HTTP/1.1 connection open

## Goal

A request handler can have an HTTP/1.x answer that keeps the connection open written within one second on the exchange's `TimeProvider`, or the connection closed without an abort.

## Context

Found while working BL-2180 (2026-11-28). `Http1AnswerWriter` bounds only an `HttpAnswer` whose `IsRefusal` is true, and a refusal always sends `Connection: close` and closes. A size refusal that leaves no request body unread keeps the connection open today (the OCI registry's mount past `--max-filesize` with no body and its chunked manifest read whole and found past 4 MiB), so its write has no deadline. Add an opt-in on `HttpAnswer`, off by default, so every other answer behaves as now; the bytes and keep-alive behaviour of an opted-in answer written in time do not change. The deadline is ADR-0006 section 5's. Check whether another lane filed the same follow-up (from BL-2178 or BL-2179) and merge the two if so. BL-2197 makes the OCI registry use it. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an opted-in answer that keeps the connection open ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows an opted-in answer written in time sends the same bytes as without the opt-in and the connection serves a second request.
- [x] The existing `Surl.HttpServing.UnitTests` pass with no change to an expected byte.
- [x] `Protocols/Http/Surl.HttpServing.UnitLibrary/CLAUDE.md` describes the opt-in.
- [x] `dotnet build Protocols/Http/Surl.HttpServing.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28: The opt-in is `HttpAnswer.AsksForWriteDeadline` (last parameter, default `false`). Tests are
  `Http1AnswerWriteDeadlineTests` with `StalledWriteConnection`.
- Choices: the deadline covers head, body of any kind and, when the answer closes anyway (the request said
  `Connection: close`), the half-close; the lingering drain stays outside it. Past it the connection is
  neither kept, aborted nor drained. A refusal has the deadline whatever the opt-in says; a takeover answer
  never has it; HTTP/2 and HTTP/3 do not read it. A `Streamed` producer must pass its token on (documented
  on `HttpAnswerBody.Streamed`). No new ADR: this applies ADR-0006 section 5 as written.
- `Http1AnswerWriter.RefusalWriteDeadline` (internal) is renamed `WriteDeadline`, since it now also bounds
  answers that are no refusal. The deadline note is now written only when the deadline's own token is
  cancelled, so a streamed producer's own cancellation is not reported as a missed deadline.
- Other lanes filed the same `Surl.HttpServing` follow-up and it had not reached this checkout, so it could
  not be merged here: lane 1's "Let an HTTP answer that keeps the connection open be written within the
  one-second write deadline" (from BL-2178; covered by this task, close it naming BL-2196; its Azure
  follow-up uses `AsksForWriteDeadline`), and lane 2's "Bound the write of a too-large answer that keeps the
  HTTP/1.1 connection open" (from BL-2179, filed as BL-2196 too, so it will be renumbered; only its Google
  Cloud Storage part remains). Both tasks already say to close or narrow themselves in this case.
- Stages: tests first (4 new cases red on unchanged writer), implement, `verify` (build clean, format clean,
  fast tests 31119 passed, 3 skipped, 0 failed), `code-reviewer` (two doc comments fixed). No conformance
  run: no server opts in yet, so no byte on the wire changes.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. HttpAnswer.AsksForWriteDeadline bounds a keep-alive HTTP/1.x answer's write to one second, closing without an abort past it
