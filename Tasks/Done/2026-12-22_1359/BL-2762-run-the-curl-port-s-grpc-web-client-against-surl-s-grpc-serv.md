---
id: BL-2762
title: Run the Curl port's --grpc-web client against surl's gRPC server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2759]
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortClientCallsGrpcWebMethodsOnSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2762 — Run the Curl port's --grpc-web client against surl's gRPC server

## Goal

An `Integration` test class runs the pinned Curl port client with `--grpc-web` against `surl grpc://...`, over HTTP/2 prior knowledge and over HTTP/1.1, and asserts that `surl` served each call.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11 (the repro command).

Oracle: ADR-0083's exception. The gRPC server is extended, so the Curl port's client, pinned by SHA-256 in `CurlPortBuilds.json`, may connect as a live client in `Integration` tests only. Its output is never an expected value. The test asserts `surl`'s event stream (the method called, the status sent) and that the exchange completed, judged by `doc/PROTOCOL-WEB.md`. `CurlPortClientCallsMethodsOnSurlOverGrpcTests` is the model.

## Acceptance criteria

- [x] `CurlPortClientCallsGrpcWebMethodsOnSurlTests` holds the two cases, `[TestCategory("Integration")]`, and passes with the pinned Curl port build present (Inconclusive when absent, as its model class is).
- [x] The assertions are on `surl`'s event stream, never on text the Curl port prints.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

The pinned port (commit 74f3f45c) accepts `--grpc-web` but its `--help all` does not list it, so the test probes it by running it. On `grpc://` the port speaks plain gRPC over HTTP/2 regardless of `--grpc-web` and `--http1.1`; on `http://` it sends `application/grpc-web+proto` and frames the `--data-binary` bytes itself, so the test uses `http://` and a protobuf file. Assertions: surl `-v` log note `gRPC-Web call /surl.test.Echo/Echo (binary, HTTP/2 or HTTP/1.1)` and exit code 0. Run 2026-12-12: both cases passed.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Both --grpc-web cases (HTTP/2 prior knowledge, HTTP/1.1) pass against surl; asserted on surl's -v gRPC-Web call note
