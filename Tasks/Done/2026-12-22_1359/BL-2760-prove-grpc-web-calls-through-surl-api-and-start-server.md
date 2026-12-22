---
id: BL-2760
title: Prove gRPC-Web calls through Surl.Api and start_server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2759]
touches: [Application/Surl.Api.UnitTests/SurlServerTests.GrpcWeb.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2760 — Prove gRPC-Web calls through Surl.Api and start_server

## Goal

Tests show that a gRPC-Web call to a `grpc://` server is answered with gRPC-Web frames from both in-process hosts:
- started in process with `SurlServerOptions`;
- started by `start_server`, where `get_exchanges` no longer shows `grpc-status: 12`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11. Today the agent twin gets a trailers-only reply with `grpc-status 12` from `start_server`. No option is added, as the amended ADR-0116 decides, so no host code is expected to change. If a test shows otherwise, fix it in the failing host, add that file to touches, and say so in Notes.

## Acceptance criteria

- [x] A test in `SurlServerTests.GrpcWeb.cs` sends a gRPC-Web unary call through the fake listener with `AreExtensionsTurnedOn = true` and reads the message and the `grpc-status:0` trailers frame.
- [x] A test in `StartServerToolTests.cs` starts a `grpc://` server, makes the call, and `get_exchanges` shows the gRPC-Web reply.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Test-only, no host change. Both tests call over HTTP/1.1 (fake connection), built from PROTOCOL-WEB: surl.test.Echo answers; no method seeded. The Api test stands for the HTTP/2 path too, since the frames are the same (BL-2758 pins HTTP/2 in GrpcWebStreamHandlerTests).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. gRPC-Web unary calls are proven through Surl.Api (fake listener) and start_server/get_exchanges: message frame then 0x80 grpc-status 0 trailers frame
