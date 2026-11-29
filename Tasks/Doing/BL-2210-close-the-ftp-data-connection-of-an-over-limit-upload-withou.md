---
id: BL-2210
title: Close the FTP data connection of an over-limit upload without a reset
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2210 — Close the FTP data connection of an over-limit upload without a reset

## Goal

An FTP `STOR` or `APPE` refused as too large - past `--max-filesize` or by an `out-of-space` fault rule - has its data connection closed (disposed, writes completed), never reset, before its `552`.

## Context

First half of BL-2204, split after its run timed out; ADR-0052 Amendment 1 (BL-2187) decides it under ADR-0006 section 5 - read it first. Today `FtpCommandResponder.AnswerUploadResult` calls `DataConnectionUploadStream.AbortConnection` on `ContentUploadResult.TooLarge`. Disposing the data connection is the graceful close (`StreamConnection` completes writes within one second and lingers two, ADR-0021). The reset after `451` and `426` stays. With pinned curl 8.21.0 a reset gives exit 55 for an upload still being sent; a graceful close gives 70. An upload the store refuses before its first read (the `out-of-space` rule) first opens its data connection with the `150` (and the TLS handshake under `PROT P`, since pinned curl exits 13 when the connection closes with no `150`), answering `425` when none can be opened. Stand-in: the same behaviour under an `out-of-space` fault rule.

The 552's one-second write deadline is BL-2211, not this task: here the `552` is still written with `ReplyAsync`.

**Reuse the timed-out run's work.** The stash named `darkfactory BL-2204 20261128-164916` (find N with `git stash list`; it has no untracked files) holds nearly all of it. Take these whole, with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`:
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/DataConnectionUploadStream.cs` (adds `OpenIfUnopenedThenCloseConnectionAsync`)
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/CLAUDE.md`
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpTlsTests.cs`
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/RecordedUploadTests.cs`
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs`, then undo its deadline part: drop `ReplyToALimitAsync` and its call (answer with `return await ReplyAsync(await ReceiveUploadAsync(...))` as before), and drop the `<returns>` change on `AnswerAsync`; keep `UploadTooLarge`, `AnswerUploadResultAsync` and `RefuseTooLargeUploadAsync`.
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpUploadTests.cs`, then remove the two tests BL-2211 takes: `Stor_AfterA552WrittenInTime_AnswersTheNextCommand` and `Stor_552NotTakenWithinTheWriteDeadline_EndsTheExchangeWithoutAbortingTheControlConnection`.

Do not apply the stash's `FtpProtocolServer.cs` change; BL-2211 takes it. If the responder's remarks mention `FtpProtocolServer.LimitReplyWriteDeadline` for the 552, leave that sentence to BL-2211 too.

## Acceptance criteria

- [ ] `STOR` and `APPE` past the upload limit leave the data connection disposed with writes not aborted, shown by tests in `Surl.Protocol.Ftp.UnitTests` over `InMemoryDataConnections`.
- [ ] A test shows the same for an upload refused by an `out-of-space` fault rule.
- [ ] The exchange-log note for both causes ends `the partial upload was deleted and the data connection was closed.`, pinned by tests.
- [ ] `dotnet build` is clean and the fast tests pass; `Surl.Protocol.Ftp.UnitLibrary` keeps 100% line and branch coverage.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2204 after its run timed out; takes its first three acceptance criteria.
- 2026-11-28: Backlog -> Doing.
