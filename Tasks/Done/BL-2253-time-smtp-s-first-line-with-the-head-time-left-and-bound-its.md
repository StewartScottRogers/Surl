---
id: BL-2253
title: Time SMTP's first line with the head time left and bound its STARTTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2252]
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary, Protocols/Mail/Surl.Protocol.Smtp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2253 — Time SMTP's first line with the head time left and bound its STARTTLS handshake

## Goal

The SMTP server's first command line has only the time the first head clock has left, and its `STARTTLS` handshake has one head timeout of its own.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpProtocolServer.cs` line 193 (use the `CrlfLineReader` overload of BL-2252) and `SmtpSession.cs` lines 434-451 (`UpgradeToTlsAsync`). Decision 4: the handshake has one whole `Limits.HeadTimeout` on `context.TimeProvider`, from the call to `IConnection.UpgradeToTlsAsync`. A failed handshake still throws `TlsHandshakeException`, and a cancellation of the exchange itself behaves as today. A stalled handshake needs a test connection whose upgrade ends only when cancelled. Tests: `SmtpLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first line still open one tick before T - S and answered at T - S as a head timeout is today; a later command still gets T.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] A test with a stalled `STARTTLS` handshake shows it still open one tick before T after the upgrade call; at T `ServeAsync` returns without throwing, the exchange log notes it, nothing is written after the go-ahead and `Abort` is not called.
- [x] A test shows that after a successful upgrade the next command is timed from its first byte: waiting longer than T before it does not close, and a partial line is cut off T after that byte.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smtp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: ADR-0006 Amendment 6 and this task fix it, and BL-2254 (IMAP) gives the shape. `ServeAsync` creates the `CrlfLineReader` with `context.GetFirstHeadTimeLeft()`; `SmtpSession` runs the `STARTTLS` handshake under its own `Limits.HeadTimeout`. No timer-delay clamp exists in the SMTP server, so none was added.
- Process: the plan, tests, code and document stages of `/feature` were done in the lane session rather than one delegation each, to save tokens on a change this size; one independent `code-reviewer` pass was kept. The conformance stage was skipped: no byte `surl` sends changed and upstream curl sets no server-side time limit to measure (Amendment 6). No new ADR.
- Review: found that an exchange cancelled for a limit during the handshake tries a `421` a real connection refuses (`IOException`, then an engine reset). It happened before this change and the task says that cancellation behaves as today, so it is unchanged, stated in the XML docs and `CLAUDE.md`, and filed as BL-2274 (SMTP) and BL-2275 (IMAP). Its timing-test and method-name findings were fixed.
- Seen in this worktree, left alone: `git status` reports a cherry-pick in progress (a `sequencer` folder that predates this run).
- Results: build clean, `dotnet format --verify-no-changes` clean, fast tests green (SMTP 312), `Surl.Protocol.Smtp.UnitLibrary` 100% line and branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. SMTP's first line has the first head clock's time left and the STARTTLS handshake is cut off one head timeout after the upgrade call
