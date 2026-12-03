---
id: BL-2329
title: Answer a TFTP write request for a read-only file with ERROR 2
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Tftp.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2329 — Answer a TFTP write request for a read-only file with ERROR 2

## Goal

A TFTP `WRQ` for a file the content store holds read-only is answered `ERROR` code 2 (access violation, RFC 1350) instead of `OACK`/`ACK 0`, so curl 8.21.0 exits 69 (`CURLE_TFTP_PERM`) with the file unchanged; a refusal found later in the transfer also ends with an `ERROR`, never with silence.

## Context

Audit 2026-12-03 (HEAD a5f4b331f, curl 8.21.0, SHA-256 `0E773709...8778`): `curl -T up.txt tftp://.../ro.txt`
with `ro.txt` read-only. Surl sent `OACK`, took `DATA 1`, then the session died with no `ERROR`
(the rename's `UnauthorizedAccessException` is not the `IOException` `TftpWriteTransfer.RunAsync`
catches), and curl timed out: exit 28.

`TftpWriteTransfer.cs` already sends `ERROR 2` with `TftpProtocolServer.AccessViolationMessage` for
`ContentUploadResult.NotPermitted`, but only after `WriteUploadAsync` has started reading, by which
time the `TftpUploadStream` has sent `OACK` or `ACK 0`. Ask the `ContentStore` query BL-2321 adds
where the write request is accepted (find it from `TftpProtocolServer`), before any reply, and answer
`ERROR 2` from the request's port as the other refusals of a request are answered. Also make
`RunAsync` answer a refusal that only appears at commit (`WriteUploadAsync` returning the ADR's result
after BL-2321) with `ERROR 2`, and make sure no exception from the store leaves the client waiting.

Stand-in: no event change; the refusal comes from the shared content store.

## Acceptance criteria

- [x] A `WriteRequestTests` test with a read-only file in an in-memory store shows a `WRQ` (with and without options) answered by exactly one `ERROR` packet, code 2, message `TftpProtocolServer.AccessViolationMessage` (bytes asserted), and no `OACK` or `ACK`.
- [x] A test shows a file made read-only after the transfer started answered `ERROR 2` after the last `DATA`, not silence, and the file unchanged.
- [x] A test shows an unexpected exception from the store during the transfer answered with an `ERROR` packet (the code the ADR names, else 0) before the transfer ends.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl 8.21.0 `lib/tftp.c` maps `TFTP_ERR_PERM` (2) to `CURLE_TFTP_PERM` (69); BL-2335 measures it.

Delivered 2026-12-03 (lane 6). ADR-0198 already decides every answer, so no new ADR and no separate
architect stage. `AnswerWriteAsync` asks `ContentStore.IsReadOnlyFile` after uploads-off and a refused
mapping, before `tsize`. The late refusal needed no production change (`AnswerAsync` already sends
ERROR 2 for `NotPermitted`). Any other exception but a cancellation sends ERROR 0 and is rethrown
after the catch block, because an await inside it leaves a branch coverage counts as missed.
Tests mark files read-only in the TFTP tests' own in-memory file system: the content library's
in-memory one has no public way to mark a file yet. Measured: TFTP library 100% line and branch,
worst CRAP 8, no failing member.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: an unexpected exception from the store sends ERROR 0 "The file could not be written." and then rethrows (decision 3).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. A TFTP WRQ for a read-only file gets ERROR 2 first; a late refusal gets ERROR 2 and an unexpected store exception ERROR 0.
