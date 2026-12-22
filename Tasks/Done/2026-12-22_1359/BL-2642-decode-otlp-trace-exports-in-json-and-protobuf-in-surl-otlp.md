---
id: BL-2642
title: Decode OTLP trace exports in JSON and protobuf in Surl.Otlp
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2641]
touches: [Protocols/Http/Surl.Otlp.UnitLibrary, Protocols/Http/Surl.Otlp.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2642 — Decode OTLP trace exports in JSON and protobuf in Surl.Otlp

## Goal

`Protocols/Http/Surl.Otlp.UnitLibrary` reads an `ExportTraceServiceRequest`, either in protobuf or in OTLP's JSON mapping, into the span records ADR-0212 names. It writes the empty `ExportTraceServiceResponse` in the same encoding.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23. The recipe wants to show what curl's span says: trace id, the `traceparent` sent, and timings. ADR-0212 (BL-2641) is the design.

Hand-write (copy and re-test, ADR-0212 decision 1) a minimal protobuf reader in this library: varint, fixed64, length-delimited, and unknown fields skipped. The `grpc` server's `ProtobufReader` is in an extended server, which this library may not reference; copying it is allowed, since code is not a verdict, but the tests are new. JSON uses `System.Text.Json` without reflection.

Oracle: specification (ADR-0210, ADR-0212).
- `opentelemetry-proto`'s `trace/v1/trace.proto`, `collector/trace/v1/trace_service.proto` and `common/v1/common.proto`, for field numbers.
- The OTLP specification's JSON rules: `traceId` and `spanId` are hex strings, not base64; enums may be integers; 64-bit integers may be strings.

Write test bytes by hand from those field numbers.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [x] A hand-encoded protobuf export with one resource, one scope and two spans (one the other's parent, each with attributes) decodes to the expected records (a test).
- [x] The same export in OTLP JSON decodes to the same records, including hex ids and string-encoded 64-bit times (a test).
- [x] A truncated varint, a wrong wire type and an id of the wrong length are each a named malformed result, never an exception out of the library (tests).
- [x] The empty response encodes as zero bytes in protobuf and `{}` in JSON (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.
- [x] The records are those of ADR-0212 decision 5 (span kind and status names, events and links, attributes typed `string`, `int`, `double`, `bool`, `bytes`, `array`, `kvlist` nested to 64), and a JSON enum given as a name rather than an integer is a named malformed result (a test).
- [x] A `google.rpc.Status` writer (code 3 and a fixed message from a closed set, never echoing input) encodes in protobuf and in JSON (tests).
- [x] `ProtobufReader` is the library's own copy (not shared with `Surl.Extended.Protocol.Grpc`) and returns named results, with packed and unpacked repeated numbers both read (tests).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the library references `Surl.Protocol.Abstractions.UnitLibrary` only; the protobuf reader is copied from the grpc server, not shared; JSON enums are integers only; Status writer added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Surl.Otlp decodes OTLP trace exports (protobuf and JSON), Status and empty-response writers; 100% line/branch, CRAP 8
