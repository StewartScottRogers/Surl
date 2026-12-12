---
id: BL-2902
title: Let SurlServerOptions configure the gRPC server's services, methods and answer messages (the Surly greet.v1.Greeter/SayHello recipe)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary/GrpcProtocolServer.cs, Application/Surl.Api/SurlServerOptions.cs, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Api.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2902 — Let SurlServerOptions configure the gRPC server's services, methods and answer messages (the Surly greet.v1.Greeter/SayHello recipe)

## Goal

A test starts a gRPC (and gRPC-Web) server through `SurlServerOptions` with its own service, method and answer message (for example `greet.v1.Greeter/SayHello` answering `0A 0B Hello, Ada.`), so the Surly recipe grpc-web-call-a-grpc-web-service-in-csharp can drop its `HttpListener`.

## Context

Found by BL-2898 (`Application/Surl.Api.UnitTests/SurlyRecipeGrpcWebCallTests.cs`). The gRPC server serves only the built-in `surl.test.Echo` service (ADR-0116 decision 1, `EchoService`), registered in `GrpcProtocolServer`; `SurlServerOptions` has no way to add a service, name a method, or choose the message it answers (or a failing `grpc-status` and `grpc-message`, which the recipe's `nameless` scenario needs). Follow the existing extension-point pattern (`SurlServerOptions.ProtocolServers`, `Stores`) with explicit AOT-safe registration, and carry it to `surl`, the `-K` file, `Surl.Mcp` and the control endpoint as configuration as data. Plan it with ADR-0116 and the Surly recipe's `program.cs` as the use case.

## Acceptance criteria

- [x] A `Surl.Api` test registers a service `greet.v1.Greeter` with method `SayHello` through `SurlServerOptions` only, and an HTTP/1.1 `application/grpc-web+proto` call to it returns the configured message frame and a `grpc-status: 0` trailers frame.
- [x] A method can be configured to end with a chosen `grpc-status` and `grpc-message` (trailers-only), as the recipe's empty-name call needs.
- [x] The option is on the command line, `-K` file and `--aihelp` pages as the repo rules require.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Decided in ADR-0116 amendment 3: a `grpc` store (`add_method` seed with `service`, `method`, `message_base64`, `status_code`, `status_message`, `keep_on_reset`; `list_methods`), reached by every host through the generic seeds and store operations (no new option, field or tool). `Surl.Api` takes it as `SurlServerOptions.Seeds` (`grpc:add_method;service=greet.v1.Greeter;method=SayHello;message_base64=CgtIZWxsbywgQWRhLg%3D%3D`). Proof: `SurlyRecipeGrpcWebCallTests` (SayHello answer, SayHello failure, added after start and reset). BL-2898 can now finish.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A test scripts greet.v1.Greeter/SayHello (answer or chosen grpc-status/message) through the grpc store seeds; ADR-0116 amendment 3
