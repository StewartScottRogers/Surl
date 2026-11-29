---
id: BL-2179
title: Bound the write of the Google Cloud Storage upload-too-large answers by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2179 — Bound the write of the Google Cloud Storage upload-too-large answers by one second

## Goal

A Google Cloud Storage upload past `--max-filesize` (`EntityTooLarge`, and the JSON API's `uploadTooLarge`) has its answer written within one second on the exchange's `TimeProvider`, then the connection closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary`, `GcsReply.Error` and `GcsReply.JsonError` build answers through `Answer` with `IsRefusal: false`, so `Http1AnswerWriter` (`Surl.HttpServing`) writes them under the exchange token. A refusal answer always carries `Connection: close` and closes, so keep today's bytes and keep-alive behaviour: an answer to a request that announced a body already closes. Leave other errors as they are. If a too-large answer keeps the connection open today (a request with no body), do not mark it a refusal: file a follow-up task for `Surl.HttpServing`, name it in Notes and add it to BL-2189's `depends-on`. The deadline is ADR-0006 section 5's. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an XML upload announced past `--max-filesize` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for the JSON API's `uploadTooLarge`.
- [x] Notes records any too-large answer that keeps the connection open and the follow-up task filed for it, or that there is none.
- [x] The existing too-large tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- The change is in `GcsReply.Error` and `GcsReply.JsonError`: `EntityTooLarge` and `uploadTooLarge` are marked
  `IsRefusal` when the request announced a body. Such an answer already closed, so the bytes and the close are
  unchanged; only the write is now bounded (ADR-0006 section 5). No new ADR: this applies that section.
- The new `GcsReplyTests` stalled-client cases (PUT Object, multipart part, JSON media and multipart insert)
  failed on the unchanged code (4 timed out) and pass now.
- Too-large answers that keep the connection open (request with no body), left unmarked, filed as BL-2200 and
  added to BL-2189's `depends-on`: XML resumable status check (`Content-Range: bytes */<total past the limit>`),
  the same on the JSON API, JSON resumable opening with `X-Upload-Content-Length` past the limit, and JSON
  `copyTo`/`rewriteTo` with no body of a source past the limit. `GcsReplyTests` pins that the first and third
  keep the connection open.
- A fault rule choosing the same row (XML `400 EntityTooLarge`, or any JSON `413`) on a request with a body is
  marked a refusal too: it is the same answer and closes the connection either way, so only its write is bounded.
- Gates: `dotnet build -warnaserror` of the solution clean, `dotnet format --verify-no-changes` clean, fast tests
  31110 passed, 0 failed, 3 skipped. No upstream curl run: `gs` is an extended server (ADR-0083).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A gs too-large answer to a request with a body is written within one second, then the connection closes; bodyless cases filed as BL-2200
