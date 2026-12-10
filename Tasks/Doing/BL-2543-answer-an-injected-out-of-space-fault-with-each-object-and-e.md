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
completed:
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

- [ ] The Log lists every server that commits an upload and its reply to the out-of-space fault before the change.
- [ ] Each answers its specification's no-space reply when `WasRefusedAsOutOfSpace` is true; its size-limit reply is unchanged.
- [ ] One byte-script test per server for the fault reply.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator: BL-2534 left the extended object servers unaudited.
- 2026-12-10: Backlog -> Doing.
