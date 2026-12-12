---
id: BL-2898
title: Prove the Surly book's grpc-web-call-a-grpc-web-service-in-csharp exchange through Surl.Api with no HttpListener
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2898 — Prove the Surly book's grpc-web-call-a-grpc-web-service-in-csharp exchange through Surl.Api with no HttpListener

## Goal

A Surl.Api test starts the gRPC server through `SurlServerOptions` and makes the Surly recipe's gRPC-Web call, getting message frames and a trailers frame, so the recipe can drop its own `HttpListener`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 11 (an addition to row 11 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\05-new-protocols\chapters\03-remote-calls-and-streams\recipes\grpc-web-call-a-grpc-web-service-in-csharp` (read `program.cs` and `recipe.adoc`; read only, never edit or commit in the Surly repository). gRPC-Web was built after v0.1.18: ADR-0116 amendment (BL-2757), HTTP/2 (BL-2758), HTTP/1.1 (BL-2759), proven through Surl.Api and `start_server` (BL-2760), trailers at shutdown (BL-2877) and ALPN `http/1.1` on `grpcs` (BL-2871). Start from BL-2760's tests. This task proves the recipe's own call, with its service, method, content type (`application/grpc-web` or `application/grpc-web-text`) and HTTP version, works as built. Expected frames come from the gRPC-Web protocol document, never from the Curl port.

## Acceptance criteria

- [ ] `Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs` starts a server through `Surl.Api` on port 0 with only `SurlServerOptions`, makes the recipe's call with `HttpClient`, and asserts the status, the message frame the test configured and the trailers frame carrying `grpc-status`.
- [ ] It uses the same HTTP version and content type the recipe's `program.cs` uses, and says which in the test name or a comment.
- [ ] Anything the recipe needs that `SurlServerOptions` cannot express is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
