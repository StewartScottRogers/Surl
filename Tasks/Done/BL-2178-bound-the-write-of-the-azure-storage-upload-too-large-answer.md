---
id: BL-2178
title: Bound the write of the Azure Storage upload-too-large answers by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2178 — Bound the write of the Azure Storage upload-too-large answers by one second

## Goal

An Azure Storage upload past `--max-filesize` (`413 RequestBodyTooLarge`) has its answer written within one second on the exchange's `TimeProvider`, then the connection closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary`, `AzureReply.Error` builds answers with `IsRefusal: false`, so `Http1AnswerWriter` (`Surl.HttpServing`) writes them under the exchange token. Callers of `RequestBodyTooLarge`: `AzurePutBlob`, `AzurePutBlock`, `AzurePutBlockList`, `AzurePathUpdate`. A refusal answer always carries `Connection: close` and closes, so keep today's bytes and keep-alive behaviour: most of these closes already, because the request announced a body. Leave other errors as they are. If a too-large answer keeps the connection open today, do not mark it a refusal: file a follow-up task for `Surl.HttpServing`, name it in Notes and add it to BL-2189's `depends-on`. The deadline is ADR-0006 section 5's. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a Put Blob announced past `--max-filesize` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for a too-large Put Block, Put Block List and Data Lake path update, or Notes records which keep the connection open and the follow-up task filed.
- [x] The existing too-large tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Change: `AzureReply.Error` sets `IsRefusal` on a `RequestBodyTooLarge` only when the answer
  leaves the request body unread, so it already closed. The refusal writer sends the same head and
  body bytes (`Connection: close` included) as the non-refusal path did for a closing answer.
- Bounded, tested in `AzureTooLargeWriteDeadlineTests`: Put Blob (announced past the limit, and
  chunked cut at it), Put Block and Data Lake append announced past the limit. The 4 tests failed
  (timed out) on unchanged code.
- Keep the connection open today, so not marked, because the body was read whole first: Put Block
  List past the limit (every case of it), a Put Block whose bytes with the staged blocks pass the
  limit, and a Data Lake append whose end passes it. The same answers close when the client sends
  `Connection: close`, and stay unbounded then too. Each keep-alive case is pinned by a test.
  Follow-ups: BL-2196 (the `Surl.HttpServing` opt-in, filed at the same time by another lane; this
  task's own copy, BL-2198, is Deferred as its duplicate) and BL-2199 (Azure uses it), both in
  BL-2189's `depends-on`.
- No ADR: ADR-0006 section 5 already gives the deadline, and the task states the rule applied.
- `/feature` stages: the change is one expression in one library, so plan, tests, implementation and
  review were done in this session without delegating to the stage agents. No conformance audit:
  no byte, option or exit code changes, and upstream curl has no Azure scheme (ADR-0083).
  `Measure-CodeQuality.ps1` was not run; tests take the new expression both ways.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A too-large Azure Storage upload answer that closes the connection is written within one second, then closes without an abort; keep-alive cases filed as BL-2198 and BL-2199
- 2026-11-28: BL-2198 duplicated another lane's BL-2196 and is Deferred; BL-2199 depends on BL-2196.
