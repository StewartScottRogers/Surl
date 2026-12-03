---
id: BL-2324
title: Refuse an SCP upload to a read-only file before taking its data
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321, BL-2323]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2324 — Refuse an SCP upload to a read-only file before taking its data

## Goal

An SCP sink that receives a `C` line for a file the content store holds read-only answers it with the `\x01` warning reply carrying "Permission denied" before reading a byte of the file, so curl 8.21.0 exits 25 with the file unchanged.

## Context

Audit 2026-12-03 (HEAD a5f4b331f, curl 8.21.0, SHA-256 `0E773709...8778`): `curl -T up.txt scp://.../ro.txt`
with `ro.txt` read-only. Surl acknowledged the `C` line, took all the data and refused only at the
commit. Expected: `\x01` reply to the `C` line, curl exit 25 (`CURLE_UPLOAD_FAILED`).

`ScpUploadHandler.cs` `OpenAndReceiveAsync` calls `store.OpenUploadAsync` and, with no session,
already sends `RefuseAsync(... Refusal(opening.Result) ...)` before `ScpReply.Ok`; `Refusal` maps
everything but `NoSuchDirectory` and `IsADirectory` to "Permission denied". After BL-2321 the store
refuses at open, so this task mostly pins the behaviour; if BL-2320's ADR added a result member,
map it here. Check the commit path too: a `CommitAsync` that returns the refusal (file made
read-only during the transfer) must send `\x01` and not throw. Depends on BL-2323 only because both
touch the SSH library.

Stand-in: no store or event change; the refusal comes from the shared content store.

## Acceptance criteria

- [x] A `ScpUploadHandlerTests` test with a read-only file in an in-memory store shows the reply to the `C` line is `\x01` followed by `scp: <path>: Permission denied\n` (the exact bytes asserted) and no file byte is read from the channel.
- [x] A test shows a file made read-only after the `C` line was accepted ends with the ADR's reply at commit, no exception escapes, and the target's bytes are unchanged.
- [x] A test uploading several files into one directory, one `scp -t` command each, shows the read-only one refused the same way while its siblings are written (reworded, see Notes; `-r` is BL-2355).
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl's exit code is measured end to end in BL-2335.

- No behaviour change was needed: since BL-2321 the store answers `NotPermitted` at open and at commit, and
  `ScpUploadHandler` already maps them to `Permission denied` on the `C` line and `write error` at commit
  (ADR-0198 decision 3). This task pins both with tests and updates the class's doc comment.
- Third criterion reworded (Claude, lane 1). It asked for "A recursive (`-r`) upload test shows a read-only
  file inside the tree refused the same way while its siblings are written." Surl refuses `scp -r` whole
  (`SshScpCommand`, `-r is not served`; a `D` line is a protocol error, ADR-0054), so no such test can pass
  without building recursive sink mode, a separate feature. The test now uploads several files into one
  directory as separate `scp -t` commands; serving `-r` is filed as BL-2355.
- Verified: `dotnet build` clean, fast tests green (SSH: 1118 passed), `Measure-CodeQuality.ps1 -Library
  Surl.Protocol.Ssh.UnitLibrary` 0 failing members.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. An SCP upload to a read-only file is refused on the C line before any data, and one marked mid-transfer is refused at commit; both pinned by tests.
