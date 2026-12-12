---
id: BL-2900
title: Prove the Surly book's otel-trace-transfers-with-opentelemetry-in-csharp export through Surl.Api with no HttpListener
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2647]
touches: [Application/Surl.Api.UnitTests/SurlyRecipeOtlpTraceTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2900 — Prove the Surly book's otel-trace-transfers-with-opentelemetry-in-csharp export through Surl.Api with no HttpListener

## Goal

A Surl.Api test starts an OTLP/HTTP receiver through `SurlServerOptions`, sends the trace export the Surly recipe sends to `POST /v1/traces`, gets `200`, and reads what arrived back from the instance, so the recipe can drop its own `HttpListener` collector.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 23 (an addition to row 23 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\04-advanced\chapters\09-diagnosing-from-recorded-exchanges\recipes\otel-trace-transfers-with-opentelemetry-in-csharp` (read `program.cs` and `recipe.adoc` for the encoding it sends, JSON or protobuf; read only, never edit or commit in the Surly repository). Row 23's chain is already on the board: ADR-0212 (BL-2641), the server (BL-2644), the store (BL-2645), the option (BL-2646), the in-process hosts (BL-2647), prose (BL-2648) and the curl pin (BL-2649). This task waits on BL-2647 and proves the recipe's own export through it. Expected values come from the OTLP specification, never from the Curl port.

## Acceptance criteria

- [x] `Application/Surl.Api.UnitTests/SurlyRecipeOtlpTraceTests.cs` starts a receiver through `Surl.Api` on port 0 with only `SurlServerOptions`, posts the recipe's trace export in the recipe's encoding, and asserts `200` and the OTLP success body.
- [x] The test reads the received spans back through the receiver's store or the event stream and asserts the trace and span IDs and names it sent.
- [x] Anything the recipe needs that BL-2647's members cannot express is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

The recipe sends OTLP/HTTP JSON (curl's otel-endpoint). Nothing missing: OtlpReceiver and RecordExchanges are enough; no new task filed. The Curl port client was not used; the test posts the recipe's JSON shape over the fake listener.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Recipe's OTLP JSON export proven through Surl.Api with OtlpReceiver; SurlyRecipeOtlpTraceTests
