---
id: BL-2317
title: Test that the S3 server bounds every limit refusal's write by one second
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.Extended.Protocol.S3.UnitTests, Surl.Composition.UnitTests]
requirement: NFR-017
created: 2026-12-02
completed: 2026-12-02
---
# BL-2317 — Test that the S3 server bounds every limit refusal's write by one second

## Goal

The S3 server has a test that stalls the client's reads at each limit of ADR-0006 section 5 and shows the refusal write is bounded by one second on the exchange's `TimeProvider`, then a graceful close.

## Context

Filed by BL-2315: its spanning test lists this server as a known gap (NFR-017). Start from `StalledWriteConnection` in the HTTP, WebSocket and HTTP proxy test projects and fix the server if the write is unbounded; remove the server from the gap list in `LimitRefusalWriteDeadlineCoverageTests`.

## Acceptance criteria

- [x] A test in `Surl.Extended.Protocol.S3.UnitTests` fails when the refusal write at any limit takes more than one second on the fake clock.

- [x] The server moves from the gap list to the coverage table in `LimitRefusalWriteDeadlineCoverageTests`.

## Notes

No production change: the S3 server answers every limit refusal through the shared HTTP/1 refusal writer, which already bounds the write by one second (`EntityTooLarge` and `RequestHeaderSectionTooLarge` are refusals). `S3LimitRefusalDeadlineTests` stalls the client for a PutObject and an UploadPart announced past `--max-filesize` and for a head past `--max-request-head`. The chunked PutObject is not a limit refusal here (no stalled write), so it is not tested. The connection-limit refusal is bounded by the serving engine (`ServingEngineTests`).

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. S3 limit-refusal writes tested and in the coverage table
