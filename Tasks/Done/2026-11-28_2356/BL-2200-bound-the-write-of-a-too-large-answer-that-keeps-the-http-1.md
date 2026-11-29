---
id: BL-2200
title: Bound the write of a too-large answer that keeps the HTTP/1.1 connection open
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2196]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2200 — Bound the write of a too-large answer that keeps the HTTP/1.1 connection open

## Goal

Each Google Cloud Storage too-large answer to a request with no body is written within one second on the exchange's `TimeProvider`, keeping today's bytes and keep-alive behaviour. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2179 (2026-11-28). `Http1AnswerWriter` bounds a write only for a refusal (`HttpAnswer.IsRefusal`), which always carries `Connection: close` and closes. These Google Cloud Storage answers go to a request with no body (`Content-Length: 0` or none), keep the connection open when the request allows it, and are written under the exchange token:

- XML resumable `PUT` with `Content-Range: bytes */<total past --max-filesize>` (`GcsResumableUpload`, `EntityTooLarge`).
- The same status check on the JSON API (`GcsJsonResumableUpload`, `uploadTooLarge`).
- JSON resumable opening `POST` whose `X-Upload-Content-Length` is past the limit (`GcsJsonResumableUpload`, `uploadTooLarge`).
- JSON `copyTo` or `rewriteTo` with no body whose source is past the limit (`GcsJsonObjectAssembly`, `uploadTooLarge`).

Use the opt-in BL-2196 adds to `HttpAnswer` in `Surl.HttpServing`; this task makes no `Surl.HttpServing` change. BL-2196's criteria do not name an answer that closes because the client sent `Connection: close`; if its opt-in leaves that write unbounded, file a follow-up. Update this library's `CLAUDE.md`, which says these have no one-second bound. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test in the Google Cloud Storage test project with a connection whose write never completes shows the XML status check ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for the JSON resumable opening.
- [x] `GcsReplyTests`' two keep-open tests still pass unchanged.
- [x] `Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary/CLAUDE.md` says which of these writes have the deadline.
- [x] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- The change is in `GcsReply`: `RefusingWhenTooLargeClosesTheConnection` is now `BoundingTheWriteWhenTooLarge`,
  which sets `HttpAnswer.AsksForWriteDeadline` on every too-large answer beside the BL-2179 refusal mark. No new
  ADR: this applies ADR-0006 section 5.
- Choice: a `HEAD` answered `400 EntityTooLarge` by a fault rule goes through the same method, so it has the
  deadline too (a `HEAD` is a request with no body; one that announced a body already closed, with the same bytes).
- An answer that closes because the client sent `Connection: close` is bounded too: `Http1AnswerWriter`'s deadline
  covers head, body and half-close (BL-2196 Notes), so no follow-up is needed.
- Choice (from review): a fault rule giving `EntityTooLarge` a status other than `400` is not the server's
  too-large answer and keeps no deadline, as under BL-2179; the library `CLAUDE.md` says so.
- Tests: six new stalled-client cases in `GcsReplyTests` (XML and JSON status check, JSON resumable opening,
  bodyless `copyTo` and `rewriteTo`, the faulted `HEAD`) timed out on the unchanged code and pass now.
- Stages: the plan was the task itself; tests first and implementation ran in the session (a one-expression
  change), `code-reviewer` was delegated. No upstream curl run: `gs` is an extended server (ADR-0083) and no byte
  on the wire changes.
- Gates: `dotnet build -warnaserror` of the solution clean, `dotnet format --verify-no-changes` clean, fast tests
  31199 passed, 3 skipped, 0 failed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Renumbered from BL-2196, which another lane took too. That task makes the `Surl.HttpServing` change, so this one now depends on it and covers only the Google Cloud Storage use.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A gs too-large answer to a request with no body is written within one second, keeping its bytes and keep-alive behaviour
