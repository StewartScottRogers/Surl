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
completed: 2026-11-29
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

- [x] A fast test drives `ServingEngine` over a `StreamConnection` on an in-memory pipe with an
      `Accept` delay on an implicit-TLS listen URL, and the handshake and one exchange complete.
- [x] An `Integration` conformance test runs the pinned curl 8.21.0 against `https` with an `Accept`
      delay and gets exit code 0.
- [x] An `Integration` conformance test runs the pinned curl 8.21.0 against SMTP with a delayed
      `STARTTLS` and `--ssl-reqd` and gets exit code 0.
- [x] The task notes name the curl build measured.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- Curl build measured (2026-11-29): the win-x64 reference build of `UpstreamCurlBuilds.json`,
  curl 8.21.0 (x86_64-w64-mingw32), Schannel, `C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256
  `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`. Both conformance cases
  exited 0. Linux and macOS were not run here.
- Fast test: `Surl.Networking.UnitTests`' `ServingEngineAcceptDelayTlsTests`, two rows (ClientHello
  during the delay, and after it).
- Conformance: `UpstreamCurlShakesHandsWithADelayedSurlTests`, a 500 ms delay in each case; each test
  also asserts the fault's "held for 0.5 s" log note, so a rule that stopped matching fails it.
- Of the `Integration` category only these two new tests were run. No production code changed.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. Fast and pinned-curl tests show an Accept delay and a delayed STARTTLS leave a staying client's TLS handshake working.
