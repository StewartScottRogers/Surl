---
id: BL-2283
title: Write nothing when FTP is cancelled for a limit during the AUTH TLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2283 — Write nothing when FTP is cancelled for a limit during the AUTH TLS handshake

## Goal

An FTP exchange cancelled for its idle timeout or maximum duration during the handshake after `AUTH TLS` or `AUTH SSL` ends without throwing, with nothing written after the `234` and no reset.

## Context

Found in BL-2275 (the IMAP twin) by reading the code; nothing was run against a real connection. `FtpProtocolServer.TryUpgradeToTlsWithinHeadTimeoutAsync` lets the exchange's cancellation out, and `FtpProtocolServer`'s serving method then calls `WriteLimitReplyAsync` with the `421`. On the production `StreamConnection` a cancelled upgrade leaves the connection unusable (`upgradeUnfinished`), so that write throws `IOException`; `TryWriteWithinLimitReplyDeadlineAsync` catches only `OperationCanceledException`, so the engine would report that the server threw and call `Abort`, a reset at a limit (ADR-0006, section 5, rules one out). The same helper upgrades a protected data connection: there the control connection stays usable, so keep the `421` on it, and check nothing is written on the unfinished data connection.

Start with a failing test whose fake connection throws `IOException` on writes after a cancelled upgrade, as `HandshakeStallingConnection.cs` in `Surl.Protocol.Imap.UnitTests` does. IMAP's fix is in `ImapSession.Authentication.cs` (`HandshakeWithinTheHeadTimeoutAsync`).

## Acceptance criteria

- [ ] A test whose fake connection refuses writes after a cancelled upgrade cancels the exchange for a limit during the `AUTH TLS` handshake and shows `ServeAsync` returns without throwing, nothing written after the `234`, `Abort` not called, and a log note that names the handshake and claims no `421`.
- [ ] A test cancels the exchange for a limit during a protected data connection's handshake and shows `ServeAsync` returns without throwing and nothing is written on that data connection.
- [ ] Shutdown during the `AUTH TLS` handshake still throws `OperationCanceledException` with no note.
- [ ] The XML docs of `FtpProtocolServer` and the library `CLAUDE.md` say what a limit during the handshake does.
- [ ] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
