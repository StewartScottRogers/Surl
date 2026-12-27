---
id: BL-3056
title: Rerun the SFTP stand-in recipe tests once on libssh2's key exchange defect
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/StandInFileUploadRecipeTests.cs, Conformance/Surl.Conformance.UnitTests/StandInObjectStoreRecipeTests.cs]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3056 — Rerun the SFTP stand-in recipe tests once on libssh2's key exchange defect

## Goal

The SFTP cases of the file-upload and object-store stand-in recipe tests no longer fail when the Windows reference curl hits libssh2's key exchange defect, and on nothing else.

## Context

ADR-0062 and its Amendment 1 (BL-3054): about 1 key exchange in 256 fails on the win-x64 reference pin. `PinnedUpstreamCurlOverSsh` reruns it once; `StandInFileUploadRecipeTests` and `StandInObjectStoreRecipeTests` run curl through `PinnedUpstreamCurl.RunReferenceForProtocolAsync`, and the first asserts exactly one `sftp` exchange, which a rerun makes two.

## Acceptance criteria

- [ ] Each SFTP stand-in recipe test runs a curl once more only when `Libssh2KeyExchangeDefect.Matches` it, and its assertions about exchanges still hold after a rerun without accepting any other extra exchange.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
