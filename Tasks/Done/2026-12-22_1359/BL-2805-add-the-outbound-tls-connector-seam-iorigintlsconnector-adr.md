---
id: BL-2805
title: Add the outbound TLS connector seam IOriginTlsConnector (ADR-0222)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2730]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2805 — Add the outbound TLS connector seam IOriginTlsConnector (ADR-0222)

## Goal

A protocol server opens an outbound TLS connection to a host and port through a seam it is injected with, never an `SslStream` of its own.

## Context

Source: ADR-0222 decision 4 (the Oblivious DoH proxy's `https` hop, RFC 9230 4.1), and ADR-0215's BL-2785 (the OHTTP relay's `https` gateway), which needs the same thing. `IOriginConnector` (`Surl.Protocol.Abstractions`) opens plain connections only, and `Surl.Networking` alone may construct an `SslStream`.

Oracle: the seam has no wire format of its own; the TLS it speaks is `Surl.Networking`'s existing client connection, and its tests are the in-memory fake and a loopback TLS test the way `Surl.Networking`'s existing client tests run.

## Acceptance criteria

- [x] `IOriginTlsConnector.ConnectAsync(host, port, serverName, verifyCertificate, timeout, cancellationToken)` is in `Surl.Protocol.Abstractions` with XML docs, returns the TLS-wrapped `IConnection` (ALPN `http/1.1`) and throws `OriginConnectionException` with the existing failures plus a named TLS failure.
- [x] `Surl.Networking` implements it over `SslStream` under the same `AllowedOriginRule` as `IOriginConnector`; `verifyCertificate: false` accepts any certificate, and `true` validates for `serverName` (tests, both).
- [x] `InMemoryOriginTlsConnector` fakes it for protocol tests, and no protocol server constructs an `SslStream` (`ProtocolIsolationTests` passes).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the changed libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. IOriginTlsConnector, InMemoryOriginTlsConnector and SocketOriginTlsConnector landed; Abstractions and Networking measured at 100% line and branch
