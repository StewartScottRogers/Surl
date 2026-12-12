---
id: BL-2759
title: Answer gRPC-Web calls over HTTP/1.1
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2758]
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2759 — Answer gRPC-Web calls over HTTP/1.1

## Goal

A connection to the gRPC listener that opens with an HTTP/1.1 `POST` (not the HTTP/2 preface) is read as HTTP/1.1. A gRPC-Web request is answered with the same frames as over HTTP/2, in a chunked or length-delimited body as the amended ADR-0116 decides. Any other HTTP/1.1 request is answered with the status the amendment names.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11 ("over HTTP/1.1 as well as HTTP/2"). The amended ADR-0116 (BL-2757) decides the reading approach. BL-2758 wrote the frames; reuse them. `AlreadyReadBytesConnection` lets the server peek at the preface and hand the bytes on. If the amendment adds a `Surl.HttpMessage` reference, add the `.csproj` change here.

Oracle: specification (ADR-0083): gRPC's `doc/PROTOCOL-WEB.md` and RFC 9112 for the framing. Test bytes are written by hand.

## Acceptance criteria

- [x] An HTTP/1.1 unary gRPC-Web call to the echo service is answered with the frames and trailers frame, checked byte for byte (a test).
- [x] Keep-alive serves a second call on the same connection (a test).
- [x] An HTTP/1.1 request that is not gRPC-Web gets the amendment's status (a test).
- [x] An HTTP/2 preface is still served as HTTP/2 (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Done in the lane. Reply is chunked (ADR-0116 BL-2759 implementation notes). Library measured 100% line, 100% branch, CA1502 clean.
- 2026-12-12: Doing -> Done. gRPC-Web over HTTP/1.1 answered through Surl.HttpMessage; grpc library 100% line and branch
