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
completed:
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

- [ ] A protobuf trace export and a JSON trace export are each answered `200` with the empty response, and the sink receives the decoded records (tests).
- [ ] An unknown content type is `415`, a malformed body is `400` with the status text ADR-0186 uses, and a gzip body is decoded (tests).
- [ ] A fault rule on the path answers before the receiver, and the sink receives nothing (a test).
- [ ] Without a receiver, every answer is as before (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.
- [ ] The receiver sits after the routes: a `--route` for `/v1/traces` answers instead of it, and a request the login refuses never reaches it (tests).
- [ ] A `400` and a `413` carry a `google.rpc.Status` body in the request's encoding and `Content-Type` (ADR-0212 decision 3), a `415` (content type, or a `Content-Encoding` that is not `identity` or `gzip`) and a `405` with `Allow: POST` carry ADR-0186's text, and a bad gzip body is `400` (tests).
- [ ] A decoded size past 16 MiB is `413`, and a path outside the three (with the prefix of `--otlp-path-prefix`) is answered as before (tests).
- [ ] One receiver serves HTTP/1.1, HTTP/2 and HTTP/3 through the shared `HttpRequestAnswerer` (a test per version).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the order is login, fault and limit, routes, receiver, content store; the `400` and `413` bodies are a Status message in the request's encoding (the specification overrides ADR-0186 there), `415` and `405` keep ADR-0186's text; gzip and identity only, 16 MiB bound.
- 2026-12-11: Backlog -> Doing.
