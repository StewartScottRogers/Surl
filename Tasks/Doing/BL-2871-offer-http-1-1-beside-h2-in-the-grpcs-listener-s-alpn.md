---
id: BL-2871
title: Offer http/1.1 beside h2 in the grpcs listener's ALPN
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2759]
touches: [Application/Surl.Composition.UnitLibrary/ImplicitTlsSchemeServer.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2871 — Offer http/1.1 beside h2 in the grpcs listener's ALPN

## Goal

The `grpcs` listener offers ALPN `h2` and `http/1.1`, so a TLS client of gRPC-Web over HTTP/1.1 (a browser-style test client) completes the handshake and is served by the first-bytes sniff.

## Context

ADR-0116 amendment 2, decision 13 ("`grpcs`"): decision 0 offered `h2` alone. `ExtendedProtocolServers.cs` registers the gRPC server through `TlsSchemes` with ALPN `h2` (see how the WebSocket registration offers `http/1.1`). Oracle: RFC 7301 and ADR-0010. Depends on BL-2759, which makes HTTP/1.1 reading exist.

## Acceptance criteria

- [ ] A TLS test offering only `http/1.1` completes the handshake and gets a gRPC-Web reply; one offering `h2` still gets HTTP/2 (tests in `Surl.Composition.UnitTests`).
- [ ] A client offering neither `h2` nor `http/1.1` is answered as the platform's TLS answers (a test).
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
