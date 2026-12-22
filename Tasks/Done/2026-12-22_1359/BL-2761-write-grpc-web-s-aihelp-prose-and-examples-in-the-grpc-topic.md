---
id: BL-2761
title: Write gRPC-Web's --aihelp prose and examples in the grpc topic
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2759]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Grpc.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Grpc.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2761 — Write gRPC-Web's --aihelp prose and examples in the grpc topic

## Goal

`surl --aihelp grpc` says that gRPC-Web is answered over HTTP/2 and HTTP/1.1 whenever the request's content type asks, with trailers in the body. It also names the content types served.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 11. BL-2759 finished the server side.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl has no `--grpc-web`, so an example's curl line is upstream curl posting the frame by hand: `curl --http2-prior-knowledge -H "content-type: application/grpc-web+proto" --data-binary @msg.bin ...`. The Curl port's flag may be named in prose, as ADR-0083 decision 8 phrases it.

## Acceptance criteria

- [x] The grpc prose names gRPC-Web, its content types, both HTTP versions and the trailers frame.
- [x] One example shows a gRPC-Web call with upstream curl.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. grpc topic now describes gRPC-Web (content types, HTTP/2 and HTTP/1.1, trailers frame) with a runnable example
