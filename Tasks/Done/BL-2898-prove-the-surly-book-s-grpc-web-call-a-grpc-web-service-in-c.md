---
id: BL-2898
title: Prove the Surly book's grpc-web-call-a-grpc-web-service-in-csharp exchange through Surl.Api with no HttpListener
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2902]
touches: [Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2898 — Prove the Surly book's grpc-web-call-a-grpc-web-service-in-csharp exchange through Surl.Api with no HttpListener

## Goal

A Surl.Api test starts the gRPC server through `SurlServerOptions` and makes the Surly recipe's gRPC-Web call, getting message frames and a trailers frame, so the recipe can drop its own `HttpListener`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 11 (an addition to row 11 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\05-new-protocols\chapters\03-remote-calls-and-streams\recipes\grpc-web-call-a-grpc-web-service-in-csharp` (read `program.cs` and `recipe.adoc`; read only, never edit or commit in the Surly repository). gRPC-Web was built after v0.1.18: ADR-0116 amendment (BL-2757), HTTP/2 (BL-2758), HTTP/1.1 (BL-2759), proven through Surl.Api and `start_server` (BL-2760), trailers at shutdown (BL-2877) and ALPN `http/1.1` on `grpcs` (BL-2871). Start from BL-2760's tests. This task proves the recipe's own call, with its service, method, content type (`application/grpc-web` or `application/grpc-web-text`) and HTTP version, works as built. Expected frames come from the gRPC-Web protocol document, never from the Curl port.

## Acceptance criteria

- [x] `Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs` starts a server through `Surl.Api` on port 0 with only `SurlServerOptions`, makes the recipe's call with `HttpClient`, and asserts the status, the message frame the test configured and the trailers frame carrying `grpc-status`.
- [x] It uses the same HTTP version and content type the recipe's `program.cs` uses, and says which in the test name or a comment.
- [x] Anything the recipe needs that `SurlServerOptions` cannot express is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Two tests start `grpc://127.0.0.1:0` through `SurlServer.StartAsync` with `AreExtensionsTurnedOn` and `AllowAnonymous` and call it with `HttpClient` over HTTP/1.1 with `application/grpc-web+proto` (the recipe's version and content type): message frame plus `0x80` trailers frame `grpc-status: 0`, and an unknown method as trailers-only `grpc-status: 12`. Criterion 1 is left unticked: the recipe's service `greet.v1.Greeter/SayHello` and its answer message cannot be configured (only the built-in `surl.test.Echo` answers, with the request message back), so the frame is the echoed one, not one the test configured. Filed as BL-2902; this task depends on it.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Criterion 1 needs BL-2902 (configurable gRPC services/answers in SurlServerOptions); two tests landed
- 2026-12-12: Blocked -> Doing. BL-2902 landed (f40292b9d): grpc store add_method seeds greet.v1.Greeter/SayHello answers and failures; SurlyRecipeGrpcWebCallTests covers them
- 2026-12-12: Criterion 1 proven by SurlyRecipeGrpcWebCallTests: Http11GrpcWebProtoPost_ToTheScriptedSayHello_* (configured Hello, Ada. frame, 0x80 trailers frame grpc-status 0, HTTP/1.1, application/grpc-web+proto) and the scripted failure (trailers-only status 3).
- 2026-12-12: Doing -> Done. Surly gRPC-Web recipe call (SayHello, HTTP/1.1, application/grpc-web+proto) proven through Surl.Api with seeded grpc store, no HttpListener
