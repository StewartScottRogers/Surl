---
id: BL-2256
title: Time FTP's first line with the head time left and bound its TLS handshakes
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2256 — Time FTP's first line with the head time left and bound its TLS handshakes

## Goal

The FTP server's first command line has only the time the first head clock has left, and each of its TLS upgrades (`AUTH TLS` and a protected data connection) has one head timeout of its own.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary`: `FtpProtocolServer.cs` lines 169-170 and `FtpLineReader.cs` line 64 (`StartHeadTimeout`, which today times every line with the same value); `FtpCommandResponder.cs` line 306 (`AUTH TLS`/`AUTH SSL`); `FtpDataConnections.cs` lines 75-92 (`ProtectAsync`), whose caller in `FtpCommandResponder.cs` answers `425` when it returns false and then disposes the data connection. Decision 4: each handshake has one whole `Limits.HeadTimeout` on `context.TimeProvider`, from its own call to `UpgradeToTlsAsync`. A handshake that fails (not one that times out) and a cancellation of the exchange behave as today. A stalled handshake needs a test connection whose upgrade ends only when cancelled. Tests: `FtpLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first line still open one tick before T - S and answered at T - S as a head timeout is today; a later command still gets T.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] Tests show a stalled `AUTH TLS` handshake is still open one tick before T and at T `ServeAsync` returns without throwing, notes it, writes nothing after `234` and does not call `Abort`; after a successful upgrade the next command is timed from its first byte.
- [x] A test shows a stalled data-connection handshake still waiting one tick before T and at T the data connection closed without `Abort`, `425` answered, the exchange log noting it, and the control connection answering the next command.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Built: `FtpLineReader.StartHeadTimeout(TimeSpan)` takes the first line's time (`GetFirstHeadTimeLeft`);
  `FtpProtocolServer.TryUpgradeToTlsWithinHeadTimeoutAsync` bounds both TLS handshakes. FTP had no timer-delay clamp to keep.
- Log notes chosen: "The TLS handshake after AUTH was not complete within the head timeout; closed the connection." and
  "The TLS handshake on the data connection was not complete within the head timeout; closed it and answered 425."
- A timed-out data connection is closed by its caller's existing dispose, which for a download or listing follows the `425` write.
- Pipeline: ADR-0006 Amendment 6 and this task already fixed the design, so the session planned, wrote tests, implemented and
  documented without delegating, to save tokens; `code-reviewer` reviewed independently (no production bug; its test gaps and
  doc corrections are applied). No `conformance-auditor` run and no curl measurement: the amendment adds no new reply bytes.
- Verified 2026-11-29: build 0 warnings, format clean, fast tests 31473 passed, 0 failed, 3 skipped; FTP library 100% line and
  branch, 0 failing members, worst CRAP 6.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. FTP's first line has only the head time left, and the AUTH TLS and data-connection handshakes each have one head timeout of their own.
