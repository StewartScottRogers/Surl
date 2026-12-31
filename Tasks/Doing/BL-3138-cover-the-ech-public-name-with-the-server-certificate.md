---
id: BL-3138
title: Cover the ECH public name with the server certificate
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3106]
touches: [Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitLibrary/ComposedServing.cs, Application/Surl.Composition.UnitTests/EchCertificateTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlRejectsStaleEchWithSurlTests.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3138 — Cover the ECH public name with the server certificate

## Goal

A client whose ECH offer is rejected can verify `surl`'s certificate for the public name.

## Context

Part of BL-3089; ADR-0240 decision 6. `ServerTlsComposition` passes hosts to `ThrowawayServerCertificate.Create`; add every served `public_name`. With `--cert`, warn at start when the certificate does not cover one.

## Acceptance criteria

- [ ] The `--self-signed` certificate covers the listen hosts and every served public name.
- [ ] A `--cert` certificate that covers no public name is warned about at start, and `surl` still starts.
- [ ] An `Integration` test shows pinned upstream curl, verifying with `--cacert`, exiting 101 on a stale `ECHConfigList`.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
