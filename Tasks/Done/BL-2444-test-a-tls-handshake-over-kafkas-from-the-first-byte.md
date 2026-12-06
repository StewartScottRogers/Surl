---
id: BL-2444
title: Test a TLS handshake over kafkas from the first byte
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests, Application/Surl.Api.UnitTests, Documentation/Conformance/Extended/Kafka.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2444 — Test a TLS handshake over kafkas from the first byte

## Goal

Kafka:Guide-Tls-1's "TLS from the first byte" is proved by a test that handshakes `kafkas`.

## Context

`Documentation/Conformance/Extended/Kafka.md` row Kafka:Guide-Tls-1 cites `TlsContractTests` (`kafkas` is implicit TLS) and `ExtendedProtocolServersTests`, and admits "no unit test handshakes `kafkas` itself". Add a test that starts `kafkas` in process (through `Surl.Api` or the composition test harness, with `--self-signed`), completes a TLS handshake from the first byte with an `SslStream` client using `RemoteCertificateValidationCallback` for the self-signed certificate, and then exchanges one Kafka request (ApiVersions) over it. Use port 0 and loopback; keep it platform-neutral. If a socket test must be `TestCategory("Integration")`, say so in the row.

Found by the matrix-assertion audit of 2026-12-05; the row now names this gap instead of claiming it. Rules: add tests only and change no production code. If the new test fails, leave it out, change neither code nor row, and file a task naming the failure. Every expected value comes from the protocol's specification and the ADRs; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] A test that handshakes `kafkas` and exchanges ApiVersions over TLS exists, passes, and is cited in Kafka:Guide-Tls-1, which no longer says no test handshakes `kafkas`.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. kafkas TLS handshake plus ApiVersions test added, row Kafka:Guide-Tls-1 cites it
