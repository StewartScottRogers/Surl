---
id: BL-2446
title: Test the grpc anonymous and bad-credentials answers
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Documentation/Conformance/Extended/Grpc.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2446 — Test the grpc anonymous and bad-credentials answers

## Goal

Grpc:Surl-Auth-3's anonymous-served and bad-credentials-still-refused halves are proved by unit tests, not only by Curl-port live tests.

## Context

`Documentation/Conformance/Extended/Grpc.md` row Grpc:Surl-Auth-3 unit-tests only the `Forbidden` to `PERMISSION_DENIED` mapping (`GrpcStreamHandlerTests.ServeStreamAsync_ForbiddenCall_IsPermissionDenied`) and admits "the anonymous-served and bad-credentials-still-refused halves have no unit test here"; the Curl-port tests it names are live evidence only. Find how the Grpc server takes the session's verdict (anonymous, unauthenticated, forbidden) in `Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary` and add `GrpcStreamHandlerTests` cases, beside the Forbidden one: (1) a call without credentials under a session that allows anonymous is served (status 0, reply written); (2) a call with wrong credentials under that same session is still refused (the status code the handler gives an Unauthenticated verdict, `UNAUTHENTICATED` 16 per statuscodes.md if that is what is built), never served as anonymous; (3) a call without credentials and without anonymous allowed is `UNAUTHENTICATED`. Cite them in the row and remove the gap note.

Found by the matrix-assertion audit of 2026-12-05; the row names this gap instead of claiming it. Rules: add tests only and change no production code. If a new test fails, or the behaviour differs from the row, leave the test out, change neither code nor row, and file a task naming the failure. Every expected value comes from the gRPC specification (https://github.com/grpc/grpc/blob/master/doc/statuscodes.md, PROTOCOL-HTTP2.md) or the ADRs, read from the source, not recalled; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] Unit tests for the anonymous-served, bad-credentials-refused and no-credentials-refused cases exist, pass, and are cited in Grpc:Surl-Auth-3.
- [x] Grpc:Surl-Auth-3 no longer says those halves have no unit test.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Three GrpcStreamHandlerTests added and cited in Grpc:Surl-Auth-3; gap note removed
