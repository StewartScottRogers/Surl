---
id: BL-2275
title: Write nothing when IMAP is cancelled for a limit during the STARTTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2275 — Write nothing when IMAP is cancelled for a limit during the STARTTLS handshake

## Goal

An IMAP exchange cancelled for its idle timeout or maximum duration during the `STARTTLS` handshake ends without throwing, with nothing more written and no reset.

## Context

Found by the review of BL-2253 (the SMTP twin is BL-2274), by reading the code; nothing was run against a real connection. `ImapSession.RunAsync` catches the cancellation and calls `CloseWithAsync` with `* BYE`. On the production `StreamConnection` a cancelled upgrade leaves the connection unusable (`upgradeUnfinished`), so the write is expected to throw `IOException`: check `CloseWithAsync` catches none, in which case the engine reports that the server threw and calls `Abort`, a reset at a limit (ADR-0006, section 5, rules one out). The POP3, FTP and LDAP in-protocol upgrades were not checked; file a task for each that has the same path.

Start in `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapSession.Authentication.cs` (`HandshakeWithinTheHeadTimeoutAsync`) and `ImapSession.cs` (`RunAsync`). The test fake `HandshakeStallingConnection.cs` stays writable after a cancelled upgrade; make it refuse writes with `IOException` as `StreamConnection` does.

## Acceptance criteria

- [x] A test whose fake connection refuses writes after a cancelled upgrade cancels the exchange for a limit during the handshake and shows `ServeAsync` returns without throwing, nothing written after the go-ahead, `Abort` not called, and a log note that names the handshake and claims no `* BYE`.
- [x] Shutdown during the handshake still throws `OperationCanceledException` with no note.
- [x] The XML docs of `ImapProtocolServer` and the library `CLAUDE.md` say what a limit during the handshake does.
- [x] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Imap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

- Plan: `HandshakeWithinTheHeadTimeoutAsync` also catches the limit's cancellation
  (`ExchangeContext.IsCancelledForALimit`), notes it and ends the session, so
  `RunAsync` never writes `* BYE` on the unfinished connection. `CloseWithAsync` did
  catch no `IOException`: the new test failed with that exception before the fix.
- The change was a few lines, so plan, test and implementation were done in the session;
  only the review was delegated (`code-reviewer`: no must-fix; one wording fix in
  `CLAUDE.md`, applied). No conformance stage: no upstream curl run changes, since the
  only byte difference is that nothing is sent where the connection could send nothing.
- No ADR: ADR-0006 section 5 (no reset at a limit) and `IConnection.UpgradeToTlsAsync`
  (unusable after a cancelled handshake) already decide it, as for the head timeout.
- Results: `dotnet build` 0 warnings, `dotnet format --verify-no-changes` clean, fast
  tests green (IMAP 851 passed), IMAP library 100% line and branch, worst CRAP 9.
- Other in-protocol upgrades, by reading the code: SMTP is BL-2274, LDAP is BL-2268,
  FTP is filed as BL-2283. POP3 has no limit farewell, so the cancellation writes
  nothing there: no task.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An IMAP exchange cancelled for a limit during the STARTTLS handshake ends cleanly: noted, nothing more written, no reset.
