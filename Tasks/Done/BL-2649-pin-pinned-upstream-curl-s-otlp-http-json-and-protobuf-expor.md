---
id: BL-2649
title: Pin pinned upstream curl's OTLP/HTTP JSON and protobuf exports against surl's receiver
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2646, BL-2643]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlExportsTelemetryToSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2649 — Pin pinned upstream curl's OTLP/HTTP JSON and protobuf exports against surl's receiver

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 posting OTLP exports to `surl`'s receiver and getting `200`:
- a JSON trace export;
- a protobuf trace export (`--data-binary @trace.pb -H "Content-Type: application/x-protobuf"`);
- a JSON metrics export;
- a JSON logs export.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23.

Oracle: the HTTP exchange is upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `--json`, `--data-binary` and `-H`. Record each request with `Record-CurlExchange.ps1` first. The payloads are hand-written from the OTLP specification. Never use the Curl port or its `--otel-endpoint`.

## Acceptance criteria

- [x] `UpstreamCurlExportsTelemetryToSurlTests` holds the four cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code (0), the `200`, the empty response body (zero bytes for protobuf, `{}` for JSON), and the record the `otlp` store keeps.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.
- [x] Three failure cases are pinned too: `Content-Type: text/plain` (`415`, exit 0, and exit 22 with `-f`), a truncated protobuf body (`400` with a `google.rpc.Status` body in protobuf) and a gzip body (`-H "Content-Encoding: gzip"`, accepted), each recorded first with `Record-CurlExchange.ps1`.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: three failure cases (415, 400 Status body, gzip) are added to the four success cases, per decision 11.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. OTLP/HTTP JSON, protobuf, gzip and failure exports from pinned curl 8.21.0 pinned against surl's receiver
