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
completed:
---
# BL-2197 — Bound the write of the OCI registry size refusals that keep the connection open

## Goal

The two OCI registry size refusals that keep the connection open are written within one second on the exchange's `TimeProvider`, or the connection is closed without an abort.

## Context

Found while working BL-2180 (2026-11-28), which bounded only the size refusals that close. The two left, in `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary`: `OciBlobUploads.MountAsync`'s `413 SIZE_INVALID` for a mount past `--max-filesize` with no request body, and `OciManifestPush.StoreAsync`'s `413 MANIFEST_INVALID` for a chunked manifest read whole and found past 4 MiB. Use the opt-in BL-2196 adds to `HttpAnswer`; set it where `OciReply.Error` reads `OciError.IsPastSizeBound`. `OciSizeRefusalTests` pins that both keep the connection open. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a mount past `--max-filesize` with no request body ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for a chunked manifest past 4 MiB read whole.
- [ ] `OciSizeRefusalTests`' existing tests pass unchanged.
- [ ] `Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary/CLAUDE.md` says both writes have the deadline.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
