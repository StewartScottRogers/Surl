---
id: BL-2274
title: Write nothing when SMTP is cancelled for a limit during the STARTTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2253]
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary, Protocols/Mail/Surl.Protocol.Smtp.UnitTests, Documentation/Planning/Decisions]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2274 — Write nothing when SMTP is cancelled for a limit during the STARTTLS handshake

## Goal

An SMTP exchange cancelled for its idle timeout or maximum duration during the `STARTTLS` handshake ends without throwing, with nothing more written and no reset.

## Context

Found by the review of BL-2253, by reading the code; nothing was run against a real connection. `SmtpSession.RunAsync` catches the cancellation and calls `WriteLimitReplyAsync` with the `421`. On the production `StreamConnection` a cancelled upgrade leaves the connection unusable (`upgradeUnfinished`), so that write throws `IOException`, which nothing catches: the engine reports that the server threw and calls `Abort`, a reset at a limit (ADR-0006, section 5, rules one out), and the exchange log note says a `421` was answered. `IConnection.UpgradeToTlsAsync` documents the connection as unusable after a cancelled handshake. Shutdown during the handshake already throws and writes nothing.

Start in `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs` (`TryHandshakeWithinTheHeadTimeoutAsync`, `RunAsync`). The test fake `HandshakeStallingConnection.cs` stays writable after a cancelled upgrade; make it refuse writes with `IOException` as `StreamConnection` does.

## Acceptance criteria

- [x] A test whose fake connection refuses writes after a cancelled upgrade cancels the exchange for a limit during the handshake and shows `ServeAsync` returns without throwing, nothing written after the `220` go-ahead, `Abort` not called, and a log note that names the handshake and claims no `421`.
- [x] Shutdown during the handshake still throws `OperationCanceledException` with no note.
- [x] The XML docs of `SmtpProtocolServer` and the library `CLAUDE.md` say what a limit during the handshake does.
- [x] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smtp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

- Plan: `SmtpSession.TryHandshakeWithinTheHeadTimeoutAsync` catches a limit's cancellation (`ExchangeContext.IsCancelledForALimit`), notes it and ends the session, so `RunAsync` never tries the `421`. No `SurlExitCode` is involved. Stand-in use: a test with a short idle timeout or maximum duration sees the exchange end cleanly and reads why in the exchange log.
- Decision: ADR-0006 Amendment 8 records it, since ADR-0006 section 5, ADR-0053 decision 7 and ADR-0059 decision 2 say `421`. `Documentation/Planning/Decisions` was added to `touches` for it; no task in `Doing` named it.
- Test first: `ServeAsync_CancelledForALimitDuringTheHandshake_NotesItAndEndsWithNothingMoreWritten` failed with the fake's `IOException` out of `ServeAsync` before the fix.
- Process: plan, tests, code and document stages of `/feature` were done in the lane session, to save tokens on a change this size (as in BL-2253); one independent `code-reviewer` pass was kept. Conformance was skipped: a real connection could not send the `421` once its handshake had started, and upstream curl sets no server-side time limit to measure.
- Review: nothing under Must fix. Its Should fix (record the decision in an ADR) and its wording and test points were applied.
- Results: build clean, `dotnet format --verify-no-changes` clean on both projects, fast tests green (SMTP 313), `Surl.Protocol.Smtp.UnitLibrary` 100% line and branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. SMTP cancelled for a limit during the STARTTLS handshake ends without throwing, with a log note, nothing more written and no reset
