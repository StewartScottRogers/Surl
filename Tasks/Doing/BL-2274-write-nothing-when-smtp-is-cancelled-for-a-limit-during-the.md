---
id: BL-2274
title: Write nothing when SMTP is cancelled for a limit during the STARTTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2253]
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary, Protocols/Mail/Surl.Protocol.Smtp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2274 — Write nothing when SMTP is cancelled for a limit during the STARTTLS handshake

## Goal

An SMTP exchange cancelled for its idle timeout or maximum duration during the `STARTTLS` handshake ends without throwing, with nothing more written and no reset.

## Context

Found by the review of BL-2253, by reading the code; nothing was run against a real connection. `SmtpSession.RunAsync` catches the cancellation and calls `WriteLimitReplyAsync` with the `421`. On the production `StreamConnection` a cancelled upgrade leaves the connection unusable (`upgradeUnfinished`), so that write throws `IOException`, which nothing catches: the engine reports that the server threw and calls `Abort`, a reset at a limit (ADR-0006, section 5, rules one out), and the exchange log note says a `421` was answered. `IConnection.UpgradeToTlsAsync` documents the connection as unusable after a cancelled handshake. Shutdown during the handshake already throws and writes nothing.

Start in `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs` (`TryHandshakeWithinTheHeadTimeoutAsync`, `RunAsync`). The test fake `HandshakeStallingConnection.cs` stays writable after a cancelled upgrade; make it refuse writes with `IOException` as `StreamConnection` does.

## Acceptance criteria

- [ ] A test whose fake connection refuses writes after a cancelled upgrade cancels the exchange for a limit during the handshake and shows `ServeAsync` returns without throwing, nothing written after the `220` go-ahead, `Abort` not called, and a log note that names the handshake and claims no `421`.
- [ ] Shutdown during the handshake still throws `OperationCanceledException` with no note.
- [ ] The XML docs of `SmtpProtocolServer` and the library `CLAUDE.md` say what a limit during the handshake does.
- [ ] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smtp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
