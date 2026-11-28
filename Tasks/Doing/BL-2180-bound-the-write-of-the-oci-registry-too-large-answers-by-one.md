---
id: BL-2180
title: Bound the write of the OCI registry too-large answers by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2180 — Bound the write of the OCI registry too-large answers by one second

## Goal

An OCI registry blob or manifest refused for its size (`413` `SIZE_INVALID` or the too-large `MANIFEST_INVALID`) has its answer written within one second on the exchange's `TimeProvider`, then the connection closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary`, `OciReply.Error` builds answers with `IsRefusal: false`, so `Http1AnswerWriter` (`Surl.HttpServing`) writes `OciError.SizeTooLarge` and `OciError.ManifestTooLarge` (`OciBlobUploads`, `OciManifestPush`) under the exchange token. A refusal answer always carries `Connection: close` and closes, so keep today's bytes and keep-alive behaviour. Some of these answers keep the connection open today (a reply after `AfterBodyRead()`, or a cross-repository mount copy with no body): do not mark those refusals; file a follow-up task for `Surl.HttpServing`, name it in Notes and add it to BL-2189's `depends-on`. The deadline is ADR-0006 section 5's. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a blob upload past `--max-filesize` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for a manifest announced past the manifest bound.
- [ ] Notes records each too-large answer that keeps the connection open and the follow-up task filed for it, or that there is none.
- [ ] The existing too-large tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
