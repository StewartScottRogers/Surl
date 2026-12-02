---
id: BL-2271
title: Keep the SMB head timeout running until a negotiate is answered
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2234]
touches: [Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2271 — Keep the SMB head timeout running until a negotiate is answered

## Goal

An SMB connection that sends no negotiate within the first head clock is closed, whatever other frames it sends.

## Context

ADR-0073 decision 7 gives `--head-timeout` to the negotiate request (ADR-0006's "first packet").
`SmbExchange.ReadFirstMessageAsync` (`Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary/SmbExchange.cs`)
stops the clock at the first frame that is not a NetBIOS keep-alive, whatever it holds. A session setup or
tree connect sent first is answered `ERRSRV/ERRerror` or `ERRSRV/ERRbaduid` and the connection stays open
(`SmbProtocolServerTests.SessionSetup_BeforeNegotiate_IsServerError` shows the first of those answers), as does a first message past `--max-message` with an
SMB header. Later reads have no head timeout, so such a client is bounded only by the idle timeout and the
maximum exchange duration. Found by code review of BL-2234, by reading the code; not run. Upstream curl always
sends the negotiate first, so its exchanges do not change.

## Acceptance criteria

- [x] A test shows a connection whose first message is not a negotiate, and which then sends none, ended when `ExchangeContext.GetFirstHeadTimeLeft()` runs out, noted `SMB connection closed: head timeout`.
- [x] A test shows a negotiate read within that time stops the clock: a later wait longer than the head timeout is not cut off.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smb.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs and the project's `CLAUDE.md` say when the head clock stops, and ADR-0073 is amended if the behaviour decided differs from its decision 7.

## Notes

Clock now runs until a negotiate (command 0x72) is read; earlier frames are still answered. ADR-0073 amended (2026-12-02). Tests: SessionSetupFirstThenNoNegotiate, NegotiateAfterAnotherFrame, short-message.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. SMB head clock now runs until a negotiate is read, not any first frame
