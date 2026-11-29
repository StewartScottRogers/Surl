---
id: BL-2197
title: Bound the write of the OCI registry size refusals that keep the connection open
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2196]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2197 — Bound the write of the OCI registry size refusals that keep the connection open

## Goal

The two OCI registry size refusals that keep the connection open are written within one second on the exchange's `TimeProvider`, or the connection is closed without an abort.

## Context

Found while working BL-2180 (2026-11-28), which bounded only the size refusals that close. The two left, in `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary`: `OciBlobUploads.MountAsync`'s `413 SIZE_INVALID` for a mount past `--max-filesize` with no request body, and `OciManifestPush.StoreAsync`'s `413 MANIFEST_INVALID` for a chunked manifest read whole and found past 4 MiB. Use the opt-in BL-2196 adds to `HttpAnswer`; set it where `OciReply.Error` reads `OciError.IsPastSizeBound`. `OciSizeRefusalTests` pins that both keep the connection open. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a mount past `--max-filesize` with no request body ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for a chunked manifest past 4 MiB read whole.
- [x] `OciSizeRefusalTests`' existing tests pass unchanged.
- [x] `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary/CLAUDE.md` says both writes have the deadline.
- [x] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28: `OciReply.Error` now sets `HttpAnswer.AsksForWriteDeadline` from `OciError.IsPastSizeBound`; a
  past-bound error that leaves the body unread is still a refusal, which has the deadline anyway. Fault rules
  never choose a past-bound error, so their answers are unchanged. No new ADR: this applies ADR-0006 section 5.
- Tests: `OciSizeRefusalTests` gained `ServeAsync_MountPastMaxFilesizeWithNoBodyToAStalledClient_...` and
  `ServeAsync_ChunkedManifestPast4MiBReadWholeToAStalledClient_...`. No existing test method changed; the
  shared private helper takes extra token scopes (the mount needs `repository:source:pull`) and the class
  summary now says both kinds of `413` have the deadline.
- Stages: plan, tests first (both new tests red on the unchanged library), implement and document were done in
  the session, the change being one line of production code; `verify` (build clean, 0 warnings; format clean;
  fast tests 31193 passed, 3 skipped, 0 failed); `code-reviewer` (nothing to fix). No conformance run: `oci` is
  an extended server upstream curl cannot speak, and an answer written in time sends the same bytes.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Both OCI size refusals that keep the connection open are written within one second or the connection closes without an abort
