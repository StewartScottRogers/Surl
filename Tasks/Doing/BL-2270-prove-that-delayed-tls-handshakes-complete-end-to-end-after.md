---
id: BL-2270
title: Prove that delayed TLS handshakes complete end to end after an Accept or STARTTLS delay
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2260, BL-2269]
touches: [Foundation/Surl.Networking.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-11-29
completed:
---
# BL-2270 — Prove that delayed TLS handshakes complete end to end after an Accept or STARTTLS delay

## Goal

Tests show that an `Accept`-stage delay and a delayed `STARTTLS` command leave a staying client's TLS
handshake working.

## Context

BL-2260 made `StreamConnection.UpgradeToTlsAsync` take over the read an ended peer-close watch left
waiting (ADR-0141, amendment 4) and tested it on the connection alone. The two paths that broke, the
engine's `Accept` hold before an implicit-TLS handshake and `CommandStageFaults` before a server's
STARTTLS upgrade, have not been run end to end. `Surl.Networking.UnitTests` already references
`Surl.Core.UnitLibrary`. Upstream curl is the pinned 8.21.0 build in `UpstreamCurlBuilds.json`.

## Acceptance criteria

- [ ] A fast test drives `ServingEngine` over a `StreamConnection` on an in-memory pipe with an
      `Accept` delay on an implicit-TLS listen URL, and the handshake and one exchange complete.
- [ ] An `Integration` conformance test runs the pinned curl 8.21.0 against `https` with an `Accept`
      delay and gets exit code 0.
- [ ] An `Integration` conformance test runs the pinned curl 8.21.0 against SMTP with a delayed
      `STARTTLS` and `--ssl-reqd` and gets exit code 0.
- [ ] The task notes name the curl build measured.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
