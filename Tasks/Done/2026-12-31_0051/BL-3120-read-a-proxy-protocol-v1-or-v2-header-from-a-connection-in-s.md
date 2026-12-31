---
id: BL-3120
title: Read a PROXY protocol v1 or v2 header from a connection in Surl.Core
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3119]
touches: [Foundation/Surl.Core.UnitLibrary/ProxyProtocolHeader.cs, Foundation/Surl.Core.UnitLibrary/ProxyProtocolHeaderReader.cs, Foundation/Surl.Core.UnitLibrary/CLAUDE.md, Foundation/Surl.Core.UnitTests/ProxyProtocolHeaderReaderTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3120 — Read a PROXY protocol v1 or v2 header from a connection in Surl.Core

## Goal

`Surl.Core` can read a PROXY protocol header from an `IConnection` and return the addresses it claims, consuming no byte after it.

## Context

Part of BL-3088; ADR-0239 decides the behaviour. New files `ProxyProtocolHeader.cs` and `ProxyProtocolHeaderReader.cs`.
Read through `IConnection.ReadAsync` with buffers never longer than what the header still needs (version 2 has a length
field; version 1 ends at CRLF, at most 107 bytes), because a TLS ClientHello may follow at once. Do not wire it into the
engine (BL-3121) and leave `HttpUpstreamTestCaseProxyHeader` alone. Specification:
https://www.haproxy.org/download/3.0/doc/proxy-protocol.txt. No shared store; the engine publishes what was read.

## Acceptance criteria

- [x] `ProxyProtocolHeaderReaderTests` reads the version 1 bytes ADR-0239 records from curl 8.21.0, for `--haproxy-protocol` and `--haproxy-clientip`.
- [x] Tests cover version 1 `TCP4`, `TCP6` and `UNKNOWN`, and version 2 `PROXY` and `LOCAL` with IPv4, IPv6 and skipped TLVs, from the specification.
- [x] Every malformed, truncated and over-long case ADR-0239 names returns a refusal with a reason, without throwing.
- [x] A test with the header and more bytes in one segment shows that the next read returns exactly the following bytes.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Core.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Result types are one per file: `ProxyProtocolHeaderReading.cs` is a third new file beside the two named above. A reset or a
cancelled read throws (`IOException`, `OperationCanceledException`); BL-3121 gives the latter `proxy-header-timeout`.
Measured: `Measure-CodeQuality.ps1 -Library Surl.Core.UnitLibrary`, 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Surl.Core reads a PROXY protocol v1 or v2 header from a connection, consuming no byte after it
