---
id: BL-2239
title: Time the AMQP 1.0 opening with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2239 — Time the AMQP 1.0 opening with the first head time left

## Goal

The AMQP 1.0 opening, from the first protocol header to `open`, has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/Amqp1Container.cs`, lines 101-110: one `CancellationTokenSource`, made through the `TimerDelay` clamp, bounds the negotiation and is passed on to the container connection up to `open`. The upgrade a TLS protocol header asks for stays inside this clock (decision 4). Frames after `open` have no head timeout. Tests: `Amqp1ContainerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an unfinished opening still open one tick before T - S and ended at T - S as a head timeout is today (closed with no bytes, noted).
- [x] A test shows a handshake stalled after the TLS protocol header is also cut off at T - S, not given a timeout of its own.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Amqp1.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `Amqp1Container.ServeAsync` times its one head clock with
  `TimerDelay(context.GetFirstHeadTimeLeft())`; the clamp is unchanged. Zero time left needs no
  special case: a zero delay gives an already-cancelled source, and the existing head-timeout path
  runs. No `SurlExitCode` is involved: a head timeout ends one exchange only. No ADR needed
  (ADR-0006 Amendment 6 already decides it).
- Tests: four new ones in `Amqp1ContainerTests`, a `StallingUpgradeConnection` fake, and
  `ManualTimeProvider` now overrides `GetTimestamp` and `TimestampFrequency`. There is no README.
- Conformance stage skipped: no option, exit code or wire byte changed, and upstream curl has no
  `amqp1` scheme (ADR-0083).
- Review: no Must fix or Should fix items.
- Verify, 2026-11-29: build 0 warnings, format clean, fast tests 31431 passed, 0 failed, 3 skipped;
  `Measure-CodeQuality.ps1` for the library: 0 failing members. The first full run had one failure
  in an untouched project (`WebTransportSessionTests.ServeAsync_DatagramCapsulesPassMaxFilesize_CloseTheSessionWithCode1ThenFin`),
  which passed on three reruns and in the second full run; filed as BL-2272.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The AMQP 1.0 opening up to open, a TLS upgrade and SASL included, now has only the first head time left (ADR-0006 Amendment 6).
