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
completed: 2026-11-29
---
# BL-2231 — Time LDAP's first message with the head time left and bound its StartTLS handshake

## Goal

The LDAP server's first message has only the time the first head clock has left, and its `StartTLS` handshake has one head timeout of its own.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary/LdapSession.cs`: `ReadFirstFrameAsync` (lines 95-115) and the `UpgradeToTlsAsync` call in `AnswerStartTlsAsync` (line 265). Decision 4: the handshake has one whole `Limits.HeadTimeout` on `context.TimeProvider`, from that call. `AnswerStartTlsAsync` returns no value today, so ending the session after the timeout needs a way back to the loop in `RunAsync`. The timeout is not a limit cancellation of the exchange, so no Notice of Disconnection is sent for it. A failed handshake still throws `TlsHandshakeException`. Later messages have no head timeout (ADR-0072 decision 6), after an upgrade too. A stalled handshake needs a test connection whose upgrade ends only when cancelled. Tests: `LdapProtocolServerLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first message still open one tick before T - S and answered at T - S as a head timeout is today.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] A test with a stalled `StartTLS` handshake shows it still open one tick before T after the upgrade call; at T `ServeAsync` returns without throwing, the exchange log notes it, nothing is written after the success response (no Notice of Disconnection) and `Abort` is not called.
- [x] A test shows that after a successful upgrade the next message is bounded as any later one: advancing past T with no message, or part of one, does not close the connection.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ldap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: the task file and ADR-0006 Amendment 6 (decisions 3 and 4) were the whole plan, so `protocol-architect`,
  `test-writer`, `protocol-implementer` and `align-and-document` were not spawned; those stages ran in the lane's
  session, tests first. `code-reviewer` ran as its own agent. `conformance-auditor` was not run: no byte, option or exit
  code changes, only when Surl closes, which the amendment decides.
- `ReadFirstFrameAsync` times the first message with `context.GetFirstHeadTimeLeft()`. There was no timer-delay clamp in
  this project to keep. A time left of zero gives an already-cancelled token, so the exchange ends at once.
- `UpgradeToTlsWithinTheHeadTimeoutAsync` bounds the handshake; the way back to the loop in `RunAsync` is the field
  `isStartTlsHandshakeTimedOut`, read where `isDroppedByAFault` already is.
- Before the change, the first-head, already-run-out and stalled-handshake tests hung (the test run was aborted by the
  hang timeout). The infinite-timeout, shutdown and after-upgrade tests pin behaviour that already held.
- Review: three tests asserted on `IsCompleted` and the timer count after the clock had moved, so they could pass with a
  wrong timer. They now read `ManualTimeProvider.PendingTimerCount` at the moments that tell them apart.
- Filed BL-2261 (the contracts' XML docs still say no server reads the first head clock; outside `touches`) and BL-2262
  (a limit cancellation during the handshake still tries to write the Notice of Disconnection; behaviour that predates
  this task).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. LDAP times its first message with the head time left and ends a stalled StartTLS handshake after one head timeout
