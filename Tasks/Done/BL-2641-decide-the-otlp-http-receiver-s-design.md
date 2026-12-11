---
id: BL-2641
title: Decide the OTLP/HTTP receiver's design
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2609, BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0212-the-otlp-http-receiver.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2641 — Decide the OTLP/HTTP receiver's design

## Goal

ADR-0212 designs an opt-in OpenTelemetry receiver on the HTTP listener, covering:
- `POST /v1/traces`, `/v1/metrics` and `/v1/logs`, in JSON and protobuf;
- `200` with an empty `Export*ServiceResponse`;
- what arrived, kept for the test to read: store events, the control endpoint and `surl-mcp`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23. Waiting on it: `otel-trace-transfers-with-opentelemetry` and its agent twin, and the book's "Protocols to Come" (score 8.30). Today the recipe's collector refuses the export with `401`.

Item 2 overlaps. A plain `200` is already a `routes` answer (ADR-0201, and its BL-2609 amendment), and this ADR states that as the interim answer. The receiver adds decoding and a readable record of what arrived.

Oracle: mixed.
- The HTTP exchange is upstream curl's. The pinned upstream curl 8.21.0 reference build (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `--json` and `--data-binary` but no `--otel-endpoint`, which is the Curl port's. Upstream curl can post an OTLP JSON or protobuf export, and BL-2649 pins that.
- The payloads and answers are judged by the OpenTelemetry Protocol Specification (OTLP/HTTP: paths, content types `application/json` and `application/x-protobuf`, status codes, partial success) and `opentelemetry-proto`'s `.proto` files (ADR-0210).

## Acceptance criteria

- [x] `ADR-0212-the-otlp-http-receiver.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides the following:
  - placement: `Protocols/Http/Surl.Otlp.UnitLibrary`, added to ADR-0002 decision 3's table by an amendment;
  - the option (planning name `--otlp-receiver`), its grammar and default paths;
  - the HTTP versions served;
  - the answers to an unknown content type (`415`), a malformed body (`400`) and gzip `Content-Encoding`.
- [x] Stand-in:
  - the `otlp` store: what it keeps per export (signal, resource attributes, and per span: trace id, span id, parent, name, kind, start and end times, attributes; metric names, points and log records to the depth ADR-0212 fixes), its bounds, and its read operations;
  - reset, snapshot and restore;
  - the `StoreChangedEvent` per export;
  - the faults that apply (for example `error;reply=503` to make an exporter retry).
- [x] The surfaces: the `SurlServerOptions` member, `start_server`'s reach, the `--aihelp` topic, and how `surl-mcp` reads the store (`run_store_operation`).
- [x] The ADR states what the receiver is not: no forwarding, and no OTLP over gRPC (an extended `grpc` matter, named as possible later work).
- [x] `Documentation/Product/Requirements.md` gains the receiver's row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0212 decides the OTLP/HTTP receiver, the otlp store, surfaces and follow-on task changes
