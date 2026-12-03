---
id: BL-2358
title: Refuse an OCI manifest delete by digest when its blob file is read-only
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2353]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2358 — Refuse an OCI manifest delete by digest when its blob file is read-only

## Goal

An OCI manifest delete by digest whose blob file is read-only answers `403 DENIED` and leaves `index.json` and the file as they were.

## Context

Found working BL-2353 (ADR-0198 decision 2). `OciDeletes.UnlistAsync` rewrites `index.json` and then
ignores the result of `OciRepository.DeleteBlobFile`, so a read-only manifest file is unlisted and
kept (it is then answered as a blob) while the client is told the delete was accepted.

## Acceptance criteria

- [x] A test in `Surl.Extended.Protocol.OciRegistry.UnitTests` shows a manifest delete by digest over a read-only manifest file answered `403 DENIED`, with `index.json` unchanged and the file kept.
- [x] The library builds with `-warnaserror` and keeps 100% line and branch coverage.

## Notes

`UnitTestCountingContentFileSystem.ReadOnlyFiles` in the tests project reports a file read-only.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. A manifest delete by digest over a read-only file answers 403 DENIED and restores index.json
