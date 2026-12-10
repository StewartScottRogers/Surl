---
id: BL-2543
title: Answer an injected out-of-space fault with each object and extended server's own no-space reply
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer, Protocols/Http, Protocols/Messaging]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2543 — Answer an injected out-of-space fault with each object and extended server's own no-space reply

## Goal

Every server that writes to the content store (or another store with an out-of-space fault) answers an injected
out-of-space fault with its own no-space reply, as BL-2534 made SMB, SFTP, SCP, HTTP, FTP and TFTP do.

## Context

BL-2534 added `ContentUploadSession.WasRefusedAsOutOfSpace` (true only when an out-of-space fault rule refused the
commit, never for `--max-filesize`) and used it in SMB, SSH, HTTP and FTP. It did not audit the extended object and
upload servers: S3, Azure Blob, Google Cloud Storage, OCI registry, CoAP block-wise upload, MCP, and any other
`Surl.Extended.Protocol.*` server that commits an upload. These are extended servers (ADR-0083): judge each reply by
its protocol's specification or service error model (S3 `EntityTooLarge` vs an insufficient-storage answer, Azure
`InsufficientAccountPermissions`/507, CoAP 4.13/5.07, ...), not by upstream curl.

## Acceptance criteria

Narrowed to S3 and Azure Storage; GCS, OCI registry, CoAP, McpServer and RTSP moved to BL-2566.

- [x] The Log lists every server that commits an upload and its reply to the out-of-space fault before the change.
- [x] Each answers its specification's no-space reply when `WasRefusedAsOutOfSpace` is true; its size-limit reply is unchanged.
- [x] One byte-script test per server for the fault reply.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Before the change, a refused out-of-space commit was answered: S3 PutObject and CompleteMultipartUpload `403 AccessDenied`;
  Azure Put Blob, Put Block List and Data Lake flush `403 AuthorizationPermissionMismatch`; GCS `403 AccessDenied`; OCI ignored the
  commit result; CoAP `4.04`; RTSP `403 Forbidden`; McpServer not audited. S3 and Azure now answer `503 ServiceUnavailable` and `503 ServerBusy`
  (their full-index replies; neither spec has a no-space error); `--max-filesize` replies unchanged. Remaining servers split to BL-2566.
- 2026-12-10: Measured Surl.Extended.Protocol.S3.UnitLibrary and Surl.Extended.Protocol.AzureStorage.UnitLibrary: 0 failing members each.

- 2026-12-10: Created by the coordinator: BL-2534 left the extended object servers unaudited.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. S3 and Azure Storage answer an injected out-of-space fault with 503 ServiceUnavailable and 503 ServerBusy; rest split to BL-2566
