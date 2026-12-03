---
id: BL-2204
title: Close the FTP data connection of an over-limit upload gracefully and write its 552 within one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-02
---
# BL-2204 — Close the FTP data connection of an over-limit upload gracefully and write its 552 within one second

## Goal

An FTP upload answered `552` closes its data connection without a reset, and the `552` is written within one second or the control connection is closed without a reset.

## Context

ADR-0052 Amendment 1 (BL-2187) decides this under ADR-0006 section 5; read it first. Today `FtpCommandResponder.AnswerUploadResult` calls `DataConnectionUploadStream.AbortConnection` on `ContentUploadResult.TooLarge` (the `--max-filesize` and `out-of-space` paths), and the `552` is written on `ExchangeContext.CancellationToken` alone. Disposing the data connection is the graceful close (`StreamConnection` completes writes within one second and lingers two, ADR-0021). Order stays: data connection closed, then `552`; the second starts when the `552` write starts, as `FtpProtocolServer.WriteLimitReplyAsync` times the other limit replies (ADR-0059), except that the control connection stays open after a written `552` and writes are not completed. The reset after `451` and `426` stays. With pinned curl 8.21.0 a reset gives exit 55 for an upload still being sent; a graceful close gives 70. Stand-in: the same behaviour under an `out-of-space` fault rule.

## Acceptance criteria

- [x] `STOR` and `APPE` past the upload limit leave the data connection disposed with writes not aborted, shown by tests in `Surl.Protocol.Ftp.UnitTests` over `InMemoryDataConnections`.
- [x] A test shows the same for an upload refused by an `out-of-space` fault rule.
- [x] The exchange-log note for both causes ends `the partial upload was deleted and the data connection was closed.`, pinned by tests.
- [x] A test whose control connection never completes the `552` write shows the exchange ends once one second has passed on a fake `TimeProvider`, not before, with the control connection not aborted and a log note that the deadline passed.
- [x] A test shows that after a `552` written in time the next command on the control connection is answered.
- [x] The XML comments of `DataConnectionUploadStream`, `FtpCommandResponder` and `FtpProtocolServer` say when a data connection is reset and when closed, as the code does.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed by BL-2187 to build ADR-0052 Amendment 1.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Deferred. Split into BL-2210, BL-2211 (timed out at the run's time limit)
- 2026-12-02: Deferred -> Done. Closed by its parts, all Done: BL-2210, BL-2211
