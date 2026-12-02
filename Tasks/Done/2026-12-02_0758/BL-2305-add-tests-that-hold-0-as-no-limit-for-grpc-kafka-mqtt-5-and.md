---
id: BL-2305
title: Add tests that hold 0 as no limit for gRPC, Kafka, MQTT 5 and the HTTP proxy
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: NFR-015
created: 2026-12-02
completed: 2026-12-02
---
# BL-2305 — Add tests that hold 0 as no limit for gRPC, Kafka, MQTT 5 and the HTTP proxy

## Goal

A test per server fails if `--max-message 0` (gRPC, Kafka request frames, MQTT 5 over WebSocket) or `--max-filesize 0` (the HTTP/1 proxy, MQTT 5 packets) stops meaning no limit.

## Context

Found by BL-2157's audit (2026-12-02): the code takes 0 as no limit in each, but no test sets it. `GrpcStreamHandler` maps both limits to `long.MaxValue`; `KafkaRequestFrameReader` guards with `> 0`; `Mqtt5WebSocketConnection` hands the raw value to `WebSocketFrameReader`, and `Mqtt5BrokerConnection` hands `MaxUploadBytes` to `Mqtt5PacketReader`; the HTTP/1 proxy's `JudgeBody` and `ProxyBodyCopier.CopyChunkedAsync` take `MaxUploadBytes` (its HTTP/2 handler has a 0 test, `Http2ProxyStreamHandlerTests`). Existing tests there use 3, 4, 10, 16 and 2. Stand-in: nothing to add; tests only.

## Acceptance criteria

- [x] A `GrpcStreamHandlerTests` test serves a message and a call larger than the old defaults with both limits 0 (the existing 0 row is `ServeStreamAsync_NoOrHugeLimits_IsServed`; check it really sends 0 for each).
- [x] A Kafka test reads a request frame of more than 1048576 bytes with `MaxMessageBytes` 0.
- [x] An MQTT 5 test accepts a publish and a WebSocket frame past the defaults with both limits 0.
- [x] An HTTP proxy test forwards an HTTP/1 body, fixed length and chunked, past the default with `MaxUploadBytes` 0.
- [x] Each test fails when its guard is removed, and `dotnet build` is clean.

## Notes

- gRPC: the existing `ServeStreamAsync_NoOrHugeLimits_IsServed` row (0L, 0L) does send 0 for both limits and fails if the 0-to-long.MaxValue mapping goes; a 1 MiB scripted call is impossible there (HTTP/2 receive window 65535 grants only as the handler reads), so no new gRPC test.
- Added: Kafka 1 MiB+ frame with 0; MQTT 5 packet reader PUBLISH past 1 MiB with both 0 and WebSocket frame past 1 MiB with MaxMessageBytes 0; proxy fixed-length and chunked bodies with MaxUploadBytes 0 (small bodies: removing the guard answers 413).

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Tests now hold 0 as no limit for Kafka, MQTT 5 and the HTTP proxy; gRPC's existing 0 row confirmed
