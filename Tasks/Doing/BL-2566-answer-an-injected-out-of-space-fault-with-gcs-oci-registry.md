---
id: BL-2566
title: Answer an injected out-of-space fault with GCS, OCI registry, CoAP and RTSP's own no-space reply
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer, Protocols/Http]
requirement: none
created: 2026-12-10
completed:
---
# BL-2566 — Answer an injected out-of-space fault with GCS, OCI registry, CoAP and RTSP's own no-space reply

## Goal

Google Cloud Storage, the OCI registry, CoAP block-wise upload, the MCP server and RTSP (ANNOUNCE/RECORD) answer an
out-of-space fault (`ContentUploadSession.WasRefusedAsOutOfSpace`) with their own no-space reply, as BL-2543 made S3 and
Azure Storage do.

## Context

BL-2543 did S3 (`503 ServiceUnavailable`, as a full metadata index) and Azure Blob/Data Lake (`503 ServerBusy`). Replies today:
GCS (`GcsPutObject`, `GcsUploadStaging.CommitAsync`, `GcsJsonObjectInsert`, `GcsJsonObjectAssembly`): `403 AccessDenied`;
OCI (`OciRepository`, blob session commit): the commit result is ignored; CoAP (`CoapBlock1Uploads.CommitAsync`):
`4.04 NotFound`; RTSP (`RtspRequestResponder.Uploads`): `403 Forbidden` for ANNOUNCE, RECORD only logs (RTSP is an
original protocol, judged by pinned upstream curl). Extended servers are judged by their specification (ADR-0083).
`Surl.Extended.Protocol.McpServer` also commits through the store and needs the same audit.

## Acceptance criteria

- [ ] The Log lists the McpServer commit reply before the change.
- [ ] Each of GCS, OCI, CoAP, McpServer and RTSP answers its no-space reply when `WasRefusedAsOutOfSpace` is true; its size-limit reply is unchanged.
- [ ] One byte-script test per server for the fault reply.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed.

## Notes

## Log

- 2026-12-10: Created, split from BL-2543.
- 2026-12-10: Backlog -> Doing.
