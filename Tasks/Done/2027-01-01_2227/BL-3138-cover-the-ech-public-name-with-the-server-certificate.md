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
completed: 2026-12-31
---
# BL-3138 — Cover the ECH public name with the server certificate

## Goal

A client whose ECH offer is rejected can verify `surl`'s certificate for the public name.

## Context

Part of BL-3089; ADR-0240 decision 6. `ServerTlsComposition` passes hosts to `ThrowawayServerCertificate.Create`; add every served `public_name`. With `--cert`, warn at start when the certificate does not cover one.

## Acceptance criteria

- [x] The `--self-signed` certificate covers the listen hosts and every served public name.
- [x] A `--cert` certificate that covers no public name is warned about at start, and `surl` still starts.
- [x] An `Integration` test shows pinned upstream curl, verifying with `--cacert`, exiting 101 on a stale `ECHConfigList`.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- The throwaway certificate also names each served public name that is an ASCII host name (a key file's `public_name` is any bytes; one that is not a host name is not named, and with `--cert` is warned about). The warning is written from the info level up by `ServerTlsComposition.WriteStartLines`, so `ComposedServing.cs` needed no change.
- Also touched: `ThrowawayServerCertificate` (parameter `listenHosts` renamed `hosts`) and the ECH paragraph of `AiHelpProse.Tls`.
- Coverage: `Measure-CodeQuality.ps1` reports no failing member for Surl.Composition, Surl.Networking and Surl.Cli.Help. The Integration test passed on Windows with the static 8.21.0 build.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. surl's throwaway certificate names the ECH public names and a --cert missing one is warned about; curl --cacert exits 101 on a stale list
