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
completed:
---
# BL-2762 — Run the Curl port's --grpc-web client against surl's gRPC server

## Goal

An `Integration` test class runs the pinned Curl port client with `--grpc-web` against `surl grpc://...`, over HTTP/2 prior knowledge and over HTTP/1.1, and asserts that `surl` served each call.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11 (the repro command).

Oracle: ADR-0083's exception. The gRPC server is extended, so the Curl port's client, pinned by SHA-256 in `CurlPortBuilds.json`, may connect as a live client in `Integration` tests only. Its output is never an expected value. The test asserts `surl`'s event stream (the method called, the status sent) and that the exchange completed, judged by `doc/PROTOCOL-WEB.md`. `CurlPortClientCallsMethodsOnSurlOverGrpcTests` is the model.

## Acceptance criteria

- [ ] `CurlPortClientCallsGrpcWebMethodsOnSurlTests` holds the two cases, `[TestCategory("Integration")]`, and passes with the pinned Curl port build present (Inconclusive when absent, as its model class is).
- [ ] The assertions are on `surl`'s event stream, never on text the Curl port prints.
- [ ] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
