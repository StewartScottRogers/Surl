---
id: BL-2596
title: Remove peer-reachable exception text from the FTP, SCP and SFTP servers (PeerDisclosureSourceScan KnownHits)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2577]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2596 — Remove peer-reachable exception text from the FTP, SCP and SFTP servers (PeerDisclosureSourceScan KnownHits)

## Goal

None of the listed files can put exception text, an exception type or a stack trace into a byte sent to a peer, and the matching `KnownHits` rows of `PeerDisclosureSourceScanTests` are gone.

## Context

BL-2577 (ADR-0207 layer 1, NFR-019) found catch-variable uses of Message, GetType() and the like in: FtpCommandResponder, ScpDownloadHandler, ScpUploadHandler (and .Recursive) and SftpSession (and .Writes): SCP error lines and SFTP status messages are written to the peer. Each is either a real peer-bound write (fix: send a fixed surl-authored text and log the exception to the operator through the IExchangeLog) or goes only to the operator, such as a startup load error or a rethrow (fix: keep the text out of the scanned form, for example by wrapping with a fixed message, or by routing it through the log). The scan has no semantic model, so a hit on surl's own exception type, whose message surl wrote, is still resolved by one of those two rewrites. See `Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs`.

## Acceptance criteria

- [x] Each of the files above is decided: no peer-bound write holds exception text, type or stack trace, shown by a test in the library's .UnitTests that plants an exception message and checks the bytes the peer receives.
- [x] The rows of KnownHits naming this task are removed and PeerDisclosureSourceScanTests passes.
- [x] `dotnet build -warnaserror` is clean and the library's fast tests pass, coverage unchanged at 100%.

## Notes

Every site reached only the operator log, never a peer: FTP reply text is fixed and the exception goes to context.Log.Note; SCP error lines and SFTP status messages are fixed and the cause only reached the log. Restructured so the cause is carried as an Exception (SCP RefuseAfterFailureAsync, SFTP SftpWriteFailure(message, cause), SftpSessionEndedException.Reason) and reaches only the log. No wire change, so no curl output changed. Existing tests plant exceptions and assert the peer bytes.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-11: Doing -> Done. FTP, SCP and SFTP carry no exception text to a peer; KnownHits rows removed
