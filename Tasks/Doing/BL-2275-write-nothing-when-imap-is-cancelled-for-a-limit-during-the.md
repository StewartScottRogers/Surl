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
completed:
---
# BL-2275 — Write nothing when IMAP is cancelled for a limit during the STARTTLS handshake

## Goal

An IMAP exchange cancelled for its idle timeout or maximum duration during the `STARTTLS` handshake ends without throwing, with nothing more written and no reset.

## Context

Found by the review of BL-2253 (the SMTP twin is BL-2274), by reading the code; nothing was run against a real connection. `ImapSession.RunAsync` catches the cancellation and calls `CloseWithAsync` with `* BYE`. On the production `StreamConnection` a cancelled upgrade leaves the connection unusable (`upgradeUnfinished`), so the write is expected to throw `IOException`: check `CloseWithAsync` catches none, in which case the engine reports that the server threw and calls `Abort`, a reset at a limit (ADR-0006, section 5, rules one out). The POP3, FTP and LDAP in-protocol upgrades were not checked; file a task for each that has the same path.

Start in `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapSession.Authentication.cs` (`HandshakeWithinTheHeadTimeoutAsync`) and `ImapSession.cs` (`RunAsync`). The test fake `HandshakeStallingConnection.cs` stays writable after a cancelled upgrade; make it refuse writes with `IOException` as `StreamConnection` does.

## Acceptance criteria

- [ ] A test whose fake connection refuses writes after a cancelled upgrade cancels the exchange for a limit during the handshake and shows `ServeAsync` returns without throwing, nothing written after the go-ahead, `Abort` not called, and a log note that names the handshake and claims no `* BYE`.
- [ ] Shutdown during the handshake still throws `OperationCanceledException` with no note.
- [ ] The XML docs of `ImapProtocolServer` and the library `CLAUDE.md` say what a limit during the handshake does.
- [ ] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Imap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
