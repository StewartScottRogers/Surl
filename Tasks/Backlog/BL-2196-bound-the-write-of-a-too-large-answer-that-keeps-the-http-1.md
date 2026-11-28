---
id: BL-2196
title: Bound the write of a too-large answer that keeps the HTTP/1.1 connection open
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2196 — Bound the write of a too-large answer that keeps the HTTP/1.1 connection open

## Goal

`Surl.HttpServing` can write an `HttpAnswer` within one second on the exchange's `TimeProvider` and still keep the HTTP/1.1 connection open, and the Google Cloud Storage server uses it for each too-large answer to a request with no body. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2179 (2026-11-28). `Http1AnswerWriter` bounds a write only for a refusal (`HttpAnswer.IsRefusal`), which always carries `Connection: close` and closes. These Google Cloud Storage answers go to a request with no body (`Content-Length: 0` or none), keep the connection open when the request allows it, and are written under the exchange token:

- XML resumable `PUT` with `Content-Range: bytes */<total past --max-filesize>` (`GcsResumableUpload`, `EntityTooLarge`).
- The same status check on the JSON API (`GcsJsonResumableUpload`, `uploadTooLarge`).
- JSON resumable opening `POST` whose `X-Upload-Content-Length` is past the limit (`GcsJsonResumableUpload`, `uploadTooLarge`).
- JSON `copyTo` or `rewriteTo` with no body whose source is past the limit (`GcsJsonObjectAssembly`, `uploadTooLarge`).

Today's bytes and keep-alive behaviour stay. Other servers may have the same kind of answer (BL-2178, Azure Storage; BL-2180, OCI registry file their own findings): if one of them filed a task for the same `Surl.HttpServing` change, do the change once and close the other as covered. Decide first, in the task or an ADR-0006 amendment, whether section 5's deadline covers an answer that does not close the connection, and what happens to the connection when the deadline passes (a partly written answer cannot be followed by another, so it must close). `Surl.HttpServing`'s `ProtocolIsolationTests` limits stay. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A `Surl.HttpServing.UnitTests` test with a connection whose write never completes shows such an answer ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A `Surl.HttpServing.UnitTests` test shows such an answer, written in time, sends the same bytes as today and answers the next request on the connection.
- [ ] A test in the Google Cloud Storage test project shows the stalled-client case for the XML status check and for the JSON resumable opening.
- [ ] `GcsReplyTests`' two keep-open tests still pass unchanged.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28: `touches` includes the Google Cloud Storage projects because the answers listed in Context are
  made there; the `Surl.HttpServing` change has no user without them.

## Log

- 2026-11-28: Created.
