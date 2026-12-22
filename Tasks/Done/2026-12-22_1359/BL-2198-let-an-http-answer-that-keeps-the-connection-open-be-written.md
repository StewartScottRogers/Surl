---
id: BL-2198
title: Let an HTTP answer that keeps the connection open be written within the one-second write deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-17
---
# BL-2198 — Let an HTTP answer that keeps the connection open be written within the one-second write deadline

## Goal

A handler can mark an `HttpAnswer` that is no refusal so `Http1AnswerWriter` writes it within one second on the exchange's `TimeProvider`, keeping the connection open when written in time and closing it without an abort when not.

## Context

Filed while working BL-2178 (2026-11-28). A limit answer decided after the request body was read whole keeps an HTTP/1.1 connection open, so it cannot be marked `IsRefusal` (a refusal always sends `Connection: close` and closes), and `Http1AnswerWriter` writes it under the exchange token with no deadline. The Azure Storage cases are pinned in `AzureTooLargeWriteDeadlineTests` (BL-2199 uses this). BL-2179 (Google Cloud Storage) and BL-2180 (OCI registry) may need the same; if either already filed or built it, close this one naming that. The deadline is ADR-0006 section 5's (`Http1AnswerWriter.RefusalWriteDeadline`). An answer that closes without being a refusal (the client sent `Connection: close`) is bounded by the same mark. The default keeps today's behaviour. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a marked keep-alive answer ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows a marked answer written in time sends the same bytes as an unmarked one and the connection serves a second request.
- [x] A test shows a marked answer to a request with `Connection: close` is bounded the same way.
- [x] Unmarked answers behave as before: the existing `Surl.HttpServing.UnitTests` pass unchanged.
- [x] `dotnet build Protocols/Http/Surl.HttpServing.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Deferred. Duplicate of BL-2196, filed by another lane at the same time under the same ID (renumbered from BL-2196 by dedupe). BL-2199 depends on BL-2196 instead. Nothing to revisit.
- 2026-12-17: Deferred -> Done. Closed by its parts, all Done: BL-2196
