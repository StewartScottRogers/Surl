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
completed:
---
# BL-2179 — Bound the write of the Google Cloud Storage upload-too-large answers by one second

## Goal

A Google Cloud Storage upload past `--max-filesize` (`EntityTooLarge`, and the JSON API's `uploadTooLarge`) has its answer written within one second on the exchange's `TimeProvider`, then the connection closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary`, `GcsReply.Error` and `GcsReply.JsonError` build answers through `Answer` with `IsRefusal: false`, so `Http1AnswerWriter` (`Surl.HttpServing`) writes them under the exchange token. A refusal answer always carries `Connection: close` and closes, so keep today's bytes and keep-alive behaviour: an answer to a request that announced a body already closes. Leave other errors as they are. If a too-large answer keeps the connection open today (a request with no body), do not mark it a refusal: file a follow-up task for `Surl.HttpServing`, name it in Notes and add it to BL-2189's `depends-on`. The deadline is ADR-0006 section 5's. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows an XML upload announced past `--max-filesize` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for the JSON API's `uploadTooLarge`.
- [ ] Notes records any too-large answer that keeps the connection open and the follow-up task filed for it, or that there is none.
- [ ] The existing too-large tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
