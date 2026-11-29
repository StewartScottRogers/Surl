---
id: BL-2231
title: Time LDAP's first message with the head time left and bound its StartTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary, Protocols/Messaging/Surl.Protocol.Ldap.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2231 — Time LDAP's first message with the head time left and bound its StartTLS handshake

## Goal

The LDAP server's first message has only the time the first head clock has left, and its `StartTLS` handshake has one head timeout of its own.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary/LdapSession.cs`: `ReadFirstFrameAsync` (lines 95-115) and the `UpgradeToTlsAsync` call in `AnswerStartTlsAsync` (line 265). Decision 4: the handshake has one whole `Limits.HeadTimeout` on `context.TimeProvider`, from that call. `AnswerStartTlsAsync` returns no value today, so ending the session after the timeout needs a way back to the loop in `RunAsync`. The timeout is not a limit cancellation of the exchange, so no Notice of Disconnection is sent for it. A failed handshake still throws `TlsHandshakeException`. Later messages have no head timeout (ADR-0072 decision 6), after an upgrade too. A stalled handshake needs a test connection whose upgrade ends only when cancelled. Tests: `LdapProtocolServerLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete first message still open one tick before T - S and answered at T - S as a head timeout is today.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] A test with a stalled `StartTLS` handshake shows it still open one tick before T after the upgrade call; at T `ServeAsync` returns without throwing, the exchange log notes it, nothing is written after the success response (no Notice of Disconnection) and `Abort` is not called.
- [ ] A test shows that after a successful upgrade the next message is bounded as any later one: advancing past T with no message, or part of one, does not close the connection.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ldap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
