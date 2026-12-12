---
id: BL-2902
title: Let SurlServerOptions configure the gRPC server's services, methods and answer messages (the Surly greet.v1.Greeter/SayHello recipe)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary/GrpcProtocolServer.cs, Application/Surl.Api/SurlServerOptions.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2902 — Let SurlServerOptions configure the gRPC server's services, methods and answer messages (the Surly greet.v1.Greeter/SayHello recipe)

## Goal

A test starts a gRPC (and gRPC-Web) server through `SurlServerOptions` with its own service, method and answer message (for example `greet.v1.Greeter/SayHello` answering `0A 0B Hello, Ada.`), so the Surly recipe grpc-web-call-a-grpc-web-service-in-csharp can drop its `HttpListener`.

## Context

Found by BL-2898 (`Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs`). The gRPC server serves only the built-in `surl.test.Echo` service (ADR-0116 decision 1, `EchoService`), registered in `GrpcProtocolServer`; `SurlServerOptions` has no way to add a service, name a method, or choose the message it answers (or a failing `grpc-status` and `grpc-message`, which the recipe's `nameless` scenario needs). Follow the existing extension-point pattern (`SurlServerOptions.ProtocolServers`, `Stores`) with explicit AOT-safe registration, and carry it to `surl`, the `-K` file, `Surl.Mcp` and the control endpoint as configuration as data. Plan it with ADR-0116 and the Surly recipe's `program.cs` as the use case.

## Acceptance criteria

- [ ] A `Surl.Api` test registers a service `greet.v1.Greeter` with method `SayHello` through `SurlServerOptions` only, and an HTTP/1.1 `application/grpc-web+proto` call to it returns the configured message frame and a `grpc-status: 0` trailers frame.
- [ ] A method can be configured to end with a chosen `grpc-status` and `grpc-message` (trailers-only), as the recipe's empty-name call needs.
- [ ] The option is on the command line, `-K` file and `--aihelp` pages as the repo rules require.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
