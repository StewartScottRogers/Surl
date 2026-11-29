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
completed:
---
# BL-2239 — Time the AMQP 1.0 opening with the first head time left

## Goal

The AMQP 1.0 opening, from the first protocol header to `open`, has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/Amqp1Container.cs`, lines 101-110: one `CancellationTokenSource`, made through the `TimerDelay` clamp, bounds the negotiation and is passed on to the container connection up to `open`. The upgrade a TLS protocol header asks for stays inside this clock (decision 4). Frames after `open` have no head timeout. Tests: `Amqp1ContainerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an unfinished opening still open one tick before T - S and ended at T - S as a head timeout is today (closed with no bytes, noted).
- [ ] A test shows a handshake stalled after the TLS protocol header is also cut off at T - S, not given a timeout of its own.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Amqp1.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
