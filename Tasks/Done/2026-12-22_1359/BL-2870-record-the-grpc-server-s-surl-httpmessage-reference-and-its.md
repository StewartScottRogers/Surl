---
id: BL-2870
title: Record the gRPC server's Surl.HttpMessage reference and its gRPC-Web matrix rows
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2759]
touches: [Documentation/Conformance/Extended/Grpc.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2870 — Record the gRPC server's Surl.HttpMessage reference and its gRPC-Web matrix rows

## Goal

`Documentation/Conformance/Extended/Grpc.md` traces each gRPC-Web requirement of ADR-0116 amendment 2 to its test, and ADR-0002 records that the gRPC server references `Surl.HttpMessage.UnitLibrary`.

## Context

ADR-0116 amendment 2 (BL-2757), decisions 10 to 14, and FR-100. Add one "Amended" line to ADR-0002 as the HTTP proxy's (line 17) is written, and make sure `Surl.Protocol.Abstractions.UnitTests`' isolation test allows the reference. Matrix rows are written from `PROTOCOL-WEB.md` sections (Content-Type, HTTP wire protocols, Message framing, Text-encoded streams), each naming the test BL-2758 or BL-2759 wrote. Docs only after BL-2759.

## Acceptance criteria

- [x] Grpc.md has a row per decision 10 to 14 requirement, each with its test name.
- [x] ADR-0002 carries the Amended note naming the reference and its task.
- [x] No name or document says the gRPC server is HTTP/2 only without the gRPC-Web exception (the project's CLAUDE.md and GrpcProtocolServer's summary included).

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. gRPC server's Surl.HttpMessage reference recorded in ADR-0002; 24 gRPC-Web matrix rows added to Grpc.md
