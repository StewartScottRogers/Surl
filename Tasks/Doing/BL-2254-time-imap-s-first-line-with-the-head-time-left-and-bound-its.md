---
id: BL-2254
title: Time IMAP's first line with the head time left and bound its STARTTLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2252]
touches: [Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2254 — Time IMAP's first line with the head time left and bound its STARTTLS handshake

## Goal

The IMAP server's first command line has only the time the first head clock has left, and its `STARTTLS` handshake has one head timeout of its own.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapProtocolServer.cs` line 151 (use the `CrlfLineReader` overload of BL-2252) and `ImapSession.Authentication.cs` lines 38-50 (`UpgradeToTlsAsync`). Decision 4: the handshake has one whole `Limits.HeadTimeout` on `context.TimeProvider`, from the call to `IConnection.UpgradeToTlsAsync`. A failed handshake still throws `TlsHandshakeException`, and a cancellation of the exchange itself behaves as today. A stalled handshake needs a test connection whose upgrade ends only when cancelled. Tests: `ImapLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

The clocks `ImapCommandReader` starts for literals and later lines are not changed here; BL-2244 decides them.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete first line still open one tick before T - S and answered at T - S as a head timeout is today; a later command still gets T.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] A test with a stalled `STARTTLS` handshake shows it still open one tick before T after the upgrade call; at T `ServeAsync` returns without throwing, the exchange log notes it, nothing is written after the go-ahead and `Abort` is not called.
- [ ] A test shows that after a successful upgrade the next command is timed from its first byte: waiting longer than T before it does not close, and a partial line is cut off T after that byte.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Imap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
