---
id: BL-3096
title: End a fault rule's delay on a gRPC stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3096 — End a fault rule's delay on a gRPC stream when the client resets it

## Goal

End a fault rule's delay on a gRPC stream when the client resets it.

## Context

`GrpcStreamHandler.AnswerAsync` asks `GrpcCallFaults.ApplyAsync` with the connection's `ExchangeContext`, not the stream's `cancellationToken`, so a delay is held after the client resets the stream. Found by BL-3093, which fixed the HTTPS proxy. A login delay already being served stays with the exchange.

## Acceptance criteria

- [x] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [x] The failed-login delay is unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Grpc.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

`GrpcStreamHandler` now asks the fault plan with the call's token, so a reset ends the hold; coverage 0 failing members.
The login is still judged with the same token as before. That token is the call's, not the exchange's as the Context says, so a reset also
cuts a refusal delay short: filed as a follow-up.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A fault rule's delay on a gRPC stream now ends when the client resets the stream.
