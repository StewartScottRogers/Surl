---
id: BL-2644
title: Answer OTLP exports on the HTTP server with an empty Export*ServiceResponse
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2642]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2644 — Answer OTLP exports on the HTTP server with an empty Export*ServiceResponse

## Goal

Given an OTLP receiver, the HTTP server answers `POST` to the receiver's paths as follows, over every HTTP version ADR-0212 names, and hands each decoded export to a sink the store will use:
- `200`, with the empty response in the request's encoding;
- `415` for an unknown content type;
- `400` for a malformed body (a `google.rpc.Status` body, ADR-0212 decision 3).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23. Today the export is answered `401`, or `405` with `--allow-anonymous`. ADR-0212 (BL-2641) is the design.

Place the receiver as ADR-0201 decision 4 places routes: after the login and the fault rules, before the content store. Decide in code which of the receiver and the routes is asked first, as ADR-0212 says. Gzip request bodies are decompressed with `System.IO.Compression` within the upload limit.

Oracle: the HTTP exchange is pinned against upstream curl in BL-2649. The answers follow the OTLP specification's OTLP/HTTP response rules.

Stand-in: the sink is an interface the composition fills with the `otlp` store (BL-2645). Faults: a `--fault error;reply=503` scoped to the path answers before the receiver, so an exporter's retry can be tested.

## Acceptance criteria

- [x] A protobuf trace export and a JSON trace export are each answered `200` with the empty response, and the sink receives the decoded records (tests).
- [x] An unknown content type is `415`, a malformed body is `400` with the status text ADR-0186 uses, and a gzip body is decoded (tests).
- [x] A fault rule on the path answers before the receiver, and the sink receives nothing (a test).
- [x] Without a receiver, every answer is as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.
- [x] The receiver sits after the routes: a `--route` for `/v1/traces` answers instead of it, and a request the login refuses never reaches it (tests).
- [x] A `400` and a `413` carry a `google.rpc.Status` body in the request's encoding and `Content-Type` (ADR-0212 decision 3), a `415` (content type, or a `Content-Encoding` that is not `identity` or `gzip`) and a `405` with `Allow: POST` carry ADR-0186's text, and a bad gzip body is `400` (tests).
- [x] A decoded size past 16 MiB is `413`, and a path outside the three (with the prefix of `--otlp-path-prefix`) is answered as before (tests).
- [x] One receiver serves HTTP/1.1, HTTP/2 and HTTP/3 through the shared `HttpRequestAnswerer` (a test per version).

## Notes

- Built `OtlpReceiver`, `IOtlpExportSink`, `OtlpExport`, `OtlpReply` and `OtlpSignal` in `Surl.Otlp.UnitLibrary` (where ADR-0212 decision 1 places the receiver), so this task also touched that library; `OtlpMalformed` gained `InvalidGzip` and `ExportTooLarge` (with their fixed Status messages). The HTTP side is `HttpRequestAnswerer.Otlp.cs`, `HttpProtocolServer.OtlpReceiver` and `Http3ProtocolServer.OtlpReceiver`.
- Oracle: opentelemetry-proto v1.12.0 (2026-12-04), `docs/specification.md` read from `main` on 2026-12-11 (the page carries no version line): paths `/v1/traces|metrics|logs`; `application/x-protobuf` and `application/json`; success is `200` with the `Export*ServiceResponse` (empty, `partial_success` unset); gzip `Content-Encoding`; `400` for permanently bad data with a `google.rpc.Status`; `413` past the size limit; 408, 429, 502, 503 and 504 retryable. The specification names no `415`; ADR-0212 keeps ADR-0186's text for it and for `405`.
- Measured with `Measure-CodeQuality.ps1`: `Surl.Otlp.UnitLibrary` 100% line, 100% branch, worst CRAP 9, 0 failing members; `Surl.Protocol.Http.UnitLibrary` 0 failing members against the 100%/100%/10/30 thresholds.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the order is login, fault and limit, routes, receiver, content store; the `400` and `413` bodies are a Status message in the request's encoding (the specification overrides ADR-0186 there), `415` and `405` keep ADR-0186's text; gzip and identity only, 16 MiB bound.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. The HTTP server answers OTLP exports on the three paths with 200 and the empty Export*ServiceResponse, 400/413 with a Status body, 415 and 405 with ADR-0186 text, over HTTP/1.1, HTTP/2 and HTTP/3, handing decoded exports to an IOtlpExportSink
