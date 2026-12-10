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
completed: 2026-12-10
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

- [x] The Log lists the McpServer commit reply before the change.
- [x] Each of GCS, OCI, CoAP, McpServer and RTSP answers its no-space reply when `WasRefusedAsOutOfSpace` is true; its size-limit reply is unchanged.
- [x] One byte-script test per server for the fault reply.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed.

## Notes

## Log

- 2026-12-10: Created, split from BL-2543.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Started by the BL-2566 subagent at about 2026-12-10 19:35 UTC (integration begun 19:54 UTC).
- 2026-12-10: McpServer before the change: write_file under an out-of-space rule answered the tool error "the file is larger than --max-filesize" (the store answers TooLarge). Others before: GCS XML 403 AccessDenied, GCS JSON 403 forbidden, OCI 403 DENIED (commit result ignored, rename then failed), CoAP 4.04, RTSP ANNOUNCE and TEARDOWN 403 Forbidden.
- 2026-12-10: After: GCS XML 503 ServiceUnavailable, GCS JSON 503 backendError, OCI 503 UNAVAILABLE, CoAP 5.03, McpServer tool error "no space left on the store", RTSP 503 Service Unavailable (pinned libcurl 8.21.0 completes an ANNOUNCE answered 503 with CURLcode 0, status 503). Size-limit replies unchanged. ADR-0129 amendment 3 records these and BL-2543's S3 and Azure choices.
- 2026-12-10: Measured Surl.Extended.Protocol.GoogleCloudStorage, OciRegistry, Coap, McpServer and Surl.Protocol.Rtsp UnitLibrary: 0 failing members each, 100% line and branch.
- 2026-12-10: Doing -> Done. GCS, OCI, CoAP, McpServer and RTSP answer an injected out-of-space fault with their own busy reply; ADR-0129 amendment 3
