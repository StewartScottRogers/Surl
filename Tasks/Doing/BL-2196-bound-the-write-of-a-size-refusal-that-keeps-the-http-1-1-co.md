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
completed:
---
# BL-2196 — Bound the write of a size refusal that keeps the HTTP/1.1 connection open

## Goal

A request handler can have an HTTP/1.x answer that keeps the connection open written within one second on the exchange's `TimeProvider`, or the connection closed without an abort.

## Context

Found while working BL-2180 (2026-11-28). `Http1AnswerWriter` bounds only an `HttpAnswer` whose `IsRefusal` is true, and a refusal always sends `Connection: close` and closes. A size refusal that leaves no request body unread keeps the connection open today (the OCI registry's mount past `--max-filesize` with no body and its chunked manifest read whole and found past 4 MiB), so its write has no deadline. Add an opt-in on `HttpAnswer`, off by default, so every other answer behaves as now; the bytes and keep-alive behaviour of an opted-in answer written in time do not change. The deadline is ADR-0006 section 5's. Check whether another lane filed the same follow-up (from BL-2178 or BL-2179) and merge the two if so. BL-2197 makes the OCI registry use it. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows an opted-in answer that keeps the connection open ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows an opted-in answer written in time sends the same bytes as without the opt-in and the connection serves a second request.
- [ ] The existing `Surl.HttpServing.UnitTests` pass with no change to an expected byte.
- [ ] `Protocols/Http/Surl.HttpServing.UnitLibrary/CLAUDE.md` describes the opt-in.
- [ ] `dotnet build Protocols/Http/Surl.HttpServing.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
