---
id: BL-2785
title: Let the OHTTP relay forward to an https gateway URL
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2680, BL-2805, BL-2681]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2785 — Let the OHTTP relay forward to an https gateway URL

## Goal

A relay path forwards to an `https` gateway URL as it does to an `http` one.

## Context

Source: ADR-0215 decision 4 (https gateway URLs refused until this task). `IOriginConnector` opens plain connections and `Surl.Networking` has a TLS client connection; decide the smallest seam (a TLS-wrapping connector the composition injects) without a protocol server constructing an `SslStream`. Oracle: RFC 9458 section 6.2. Record the seam in an ADR-0215 amendment.

## Acceptance criteria

- [x] `--ohttp-relay /relay=https://host:port/gateway` is accepted and a test with the in-memory seam shows the sealed request forwarded and the answer returned byte for byte.
- [x] No protocol server constructs a `Socket` or `SslStream` (`ProtocolIsolationTests` passes), and certificate failure of the gateway is `502` with the text `bad gateway`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the libraries stay at 100% line and branch coverage.

## Notes

- Library seam done (ADR-0215 Amendment 2): second ObliviousRelayEndpoint constructor takes IOriginTlsConnector + verifyCertificate (default true); tested with InMemoryOriginTlsConnector, handshake failure = 502 bad gateway. Surl.Protocol.Http.UnitLibrary measured 100% line, 100% branch. The first box (the --ohttp-relay https URL accepted) needs the option BL-2681 builds, so it stays unticked; BL-2681 passes the composition's IOriginTlsConnector for an https URL, and any skip-verification switch must be an explicit security-category option with a warning.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 (BL-2730) adds IOriginTlsConnector (BL-2805) in Surl.Protocol.Abstractions for the ODoH proxy https hop; use that seam here rather than a second one, and add BL-2805 to depends-on.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Library seam landed; waiting on BL-2681 for the option (box 1).
- 2026-12-12: Doing -> Blocked. Library seam done and measured (100% line and branch); box 1 needs the --ohttp-relay option, which BL-2681 builds. Waiting on BL-2681.
- 2026-12-12: Blocked -> Doing. BL-2681 landed (1df951664); ObliviousHttpOptionTests.RelayToAnHttpsGateway_IsAcceptedWithPort443ByDefault proves box 1
- 2026-12-12: Box 1 ticked: acceptance is ObliviousHttpOptionTests.RelayToAnHttpsGateway_IsAcceptedWithPort443ByDefault (Surl.Cli.UnitTests) and the composition test ComposeAsync_HttpWithARelayToAnHttpsGateway_UsesTheTlsSeamAndChecksTheCertificateUnlessToldNotTo; forwarding byte for byte over the in-memory TLS seam is ObliviousRelayTests.AnswerAsync_HttpsGateway_ForwardsOverTlsVerifyingTheCertificateAndReturnsTheAnswerByteForByte.
- 2026-12-12: Doing -> Done. The relay forwards to an https gateway through IOriginTlsConnector, verifying the certificate by default; BL-2681's option and the library tests prove it.
