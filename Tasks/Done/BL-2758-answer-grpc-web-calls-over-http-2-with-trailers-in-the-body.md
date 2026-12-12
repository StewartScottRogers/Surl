---
id: BL-2758
title: Answer gRPC-Web calls over HTTP/2 with trailers in the body
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2757]
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2758 — Answer gRPC-Web calls over HTTP/2 with trailers in the body

## Goal

Over HTTP/2, the gRPC server answers a request of type `application/grpc-web+proto` or `application/grpc-web` with `200` and the same content type. The response messages come in length-prefixed frames, then one trailers frame (flag `0x80`) whose payload is `grpc-status` and `grpc-message` as HTTP/1-style header lines. No HTTP/2 trailers are sent. `grpc-web-text` (base64, ADR-0116 amendment 2 decision 12) is served in this task too.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11. The amended ADR-0116 (BL-2757) gives the bytes. `GrpcStreamHandler`, `GrpcRequestReader`, `GrpcResponseWriter` and `LengthPrefixedMessage` are where the work lands.

Oracle: specification (ADR-0083): gRPC's `doc/PROTOCOL-WEB.md`. Test bytes are written from it.

## Acceptance criteria

- [x] A unary call with `content-type: application/grpc-web+proto` to the echo service is answered with one message frame and a trailers frame carrying `grpc-status:0`, checked byte for byte (a test).
- [x] An unknown method gets a Trailers-Only gRPC-Web reply: `200`, the gRPC-Web `content-type`, `grpc-status: 12` and its `grpc-message` in the response headers, and an empty body (ADR-0116 amendment 2, decision 11; a test).
- [x] A call fault (`GrpcCallFaults`) answers its chosen status Trailers-Only (a test); an error after a message is a trailers frame.
- [x] `application/grpc` calls are answered exactly as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built from PROTOCOL-WEB.md (downloaded verbatim from grpc/grpc master 2026-12-12): "Content-Type", "HTTP wire protocols", "Message framing" items 1 to 4, "Text-encoded (response) streams". Tests: `GrpcWebStreamHandlerTests`, `GrpcWebTrailersFrameTests`, `GrpcWebTextDecoderTests`, `GrpcWebProfileTests`. Measured with `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Grpc.UnitLibrary`: line 100%, branch 100%, worst CRAP 10, CA1502 within 10. Shutdown after a web reply resets the stream `CANCEL` until BL-2877 adds a farewell `DATA` write (ADR-0116 implementation notes).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. gRPC-Web over HTTP/2: binary and base64 text, trailers frame in the body, Trailers-Only in headers; 100% line and branch
