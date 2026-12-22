---
id: BL-2757
title: Decide in an ADR-0116 amendment how the gRPC server answers gRPC-Web
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0116-how-the-grpc-server-answers-grpc-and-grpcs.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2757 — Decide in an ADR-0116 amendment how the gRPC server answers gRPC-Web

## Goal

An amendment to ADR-0116 decides how `Surl.Extended.Protocol.Grpc` answers a request of type `application/grpc-web+proto` or `application/grpc-web`. The reply's messages go in length-prefixed frames, followed by a trailers frame (flag `0x80`) carrying `grpc-status` and `grpc-message`. This works over HTTP/2 and over HTTP/1.1, as Envoy's gRPC-Web filter does in front of a gRPC server.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11. Waiting on it: `grpc-web-call-a-grpc-web-service` and its agent twin. In the repro, `--grpc-web` over HTTP/2 prior knowledge gets `content-type: application/grpc`, `grpc-status: 12`, `grpc-message: content-type not served`.

The gRPC server references only `Surl.Protocol.Abstractions` and `Surl.Http2` today, and HTTP/1.1 needs a request reader. The amendment decides whether it references `Surl.HttpMessage` (and whether the ADR-0002 table already allows that) or reads a minimal HTTP/1.1 head of its own.

Oracle: specification (ADR-0083, ADR-0210): gRPC's `doc/PROTOCOL-WEB.md` (github.com/grpc/grpc): content types, the trailers frame's flag bit and its HTTP/1-style header block, `grpc-web-text` base64 (in or out, decided here), and CORS (out unless asked). Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--grpc-web`; it is the Curl port's, so BL-2762 runs that client as an `Integration` test under ADR-0083.

## Acceptance criteria

- [x] ADR-0116 gains an "Amendment" section, "Decided by Claude under Stewart's delegation", deciding:
  - the content types answered;
  - the frame layout and trailer block bytes;
  - `grpc-web-text` in or out;
  - the HTTP/1.1 reading approach (with any ADR-0002 reference);
  - that no option is needed, since gRPC-Web is answered whenever the request's content type asks for it.
- [x] The amendment states what the event stream shows for a gRPC-Web call, and that existing faults (`GrpcCallFaults`) apply to it.
- [x] The amendment names how the in-process hosts reach it (a `grpc://` listen URL, already reachable from `SurlServerOptions` and `start_server`) and the `grpc` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0116 amendment 2 decides how the gRPC server answers gRPC-Web; FR-100 added; BL-2871 and BL-2870 filed
