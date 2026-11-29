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
completed: 2026-11-28
---
# BL-2180 — Bound the write of the OCI registry too-large answers by one second

## Goal

An OCI registry blob or manifest refused for its size (`413` `SIZE_INVALID` or the too-large `MANIFEST_INVALID`) has its answer written within one second on the exchange's `TimeProvider`, then the connection closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary`, `OciReply.Error` builds answers with `IsRefusal: false`, so `Http1AnswerWriter` (`Surl.HttpServing`) writes `OciError.SizeTooLarge` and `OciError.ManifestTooLarge` (`OciBlobUploads`, `OciManifestPush`) under the exchange token. A refusal answer always carries `Connection: close` and closes, so keep today's bytes and keep-alive behaviour. Some of these answers keep the connection open today (a reply after `AfterBodyRead()`, or a cross-repository mount copy with no body): do not mark those refusals; file a follow-up task for `Surl.HttpServing`, name it in Notes and add it to BL-2189's `depends-on`. The deadline is ADR-0006 section 5's. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a blob upload past `--max-filesize` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for a manifest announced past the manifest bound.
- [x] Notes records each too-large answer that keeps the connection open and the follow-up task filed for it, or that there is none.
- [x] The existing too-large tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Fix: `OciError.IsPastSizeBound` is set on `SizeTooLarge` and `ManifestTooLarge`; `OciReply.Error` makes such an answer a refusal only when it leaves the request body unread, which is exactly when it closes the connection by itself. `Http1AnswerWriter` then bounds the write by one second. Bytes and keep-alive behaviour are unchanged. A fault rule's chosen error never carries the flag, so fault answers behave as before.
- Tests: `OciSizeRefusalTests`. The two stalled-client tests failed (timed out) on unchanged code; the four close or keep-open tests passed before and after.
- Closing size refusals, now bounded: `SIZE_INVALID` for a single `POST`, a `PATCH` or a closing `PUT` past the bound, and for a mount past it that announced a body; `MANIFEST_INVALID` announced past 4 MiB, or chunked past the upload limit.
- Size refusals that keep the connection open, left unbounded: (1) `OciBlobUploads.MountAsync`, `413 SIZE_INVALID` for a mount past `--max-filesize` with no request body; (2) `OciManifestPush.StoreAsync`, `413 MANIFEST_INVALID` for a chunked manifest read whole and found past 4 MiB. A request's own `Connection: close` closes either, still unbounded. Follow-ups: BL-2196 (`Surl.HttpServing`: an opt-in deadline for an answer that keeps the connection open) and BL-2197 (OCI uses it, depends on BL-2196); both added to BL-2189's `depends-on`.
- The `feature` stages ran in this session without subagents (a two-line production change): tests first, implement, build, format, fast tests (82 assemblies, 30804 tests passed). No conformance stage: no byte changes, and upstream curl has no `oci`.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. OCI registry size refusals that close the connection are written within one second or given up on without an abort
