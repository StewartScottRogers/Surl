---
id: BL-2643
title: Decode OTLP metrics and logs exports in JSON and protobuf
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2642]
touches: [Protocols/Http/Surl.Otlp.UnitLibrary, Protocols/Http/Surl.Otlp.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2643 — Decode OTLP metrics and logs exports in JSON and protobuf

## Goal

`Surl.Otlp` reads `ExportMetricsServiceRequest` and `ExportLogsServiceRequest`, in protobuf and JSON, into the records ADR-0212 names, and writes their empty responses.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23 asks for `/v1/metrics` and `/v1/logs` beside traces. ADR-0212 (BL-2641) fixes how deep each signal is decoded. BL-2642 built the protobuf reader and the trace decoding.

Oracle: specification (ADR-0210): `opentelemetry-proto`'s `metrics/v1/metrics.proto`, `logs/v1/logs.proto` and their collector service files, and the OTLP JSON rules. Write test bytes by hand from the field numbers.

## Acceptance criteria

- [x] A protobuf and a JSON metrics export holding a gauge, a sum and a histogram decode to the expected records (tests).
- [x] A protobuf and a JSON logs export with severity, body and attributes decode to the expected records (tests).
- [x] Malformed input of each signal is a named result, never an exception (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.
- [x] Each metric type keeps what ADR-0212 decision 5 fixes: `gauge` and `sum` the value (`int` or `double`), temporality and monotonic flag; `histogram` count, sum, minimum, maximum, bucket counts, explicit bounds; `exponential_histogram` and `summary` count and sum only; exemplars are decoded then dropped (tests).
- [x] A log record keeps time, observed time, severity number and text, body (a non-string body as JSON text), attributes, trace id, span id, flags and event name (a test).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: metrics depth is fixed in ADR-0212 decision 5 (histogram buckets kept, exponential histogram and summary count and sum only); log body non-string is JSON text.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Metrics and logs decoders in JSON and protobuf; Surl.Otlp.UnitLibrary 100% line and branch; ADR-0212 amended
