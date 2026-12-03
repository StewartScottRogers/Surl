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
completed:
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

- [ ] A `ScpUploadHandlerTests` test with a read-only file in an in-memory store shows the reply to the `C` line is `\x01` followed by `scp: <path>: Permission denied\n` (the exact bytes asserted) and no file byte is read from the channel.
- [ ] A test shows a file made read-only after the `C` line was accepted ends with the ADR's reply at commit, no exception escapes, and the target's bytes are unchanged.
- [ ] A recursive (`-r`) upload test shows a read-only file inside the tree refused the same way while its siblings are written.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl's exit code is measured end to end in BL-2335.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
