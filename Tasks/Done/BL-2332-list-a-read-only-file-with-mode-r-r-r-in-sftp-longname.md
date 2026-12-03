---
id: BL-2332
title: List a read-only file with mode -r--r--r-- in SFTP longname
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2322, BL-2324]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2332 — List a read-only file with mode -r--r--r-- in SFTP longname

## Goal

The SFTP `READDIR` `longname` of a file the content store holds read-only shows the mode BL-2320's ADR amendment of ADR-0054 gives (expected `-r--r--r--`), and its `ATTRS` permissions carry no write bits, so upstream case 613's datacheck pattern `-r-???????` can match.

## Context

`Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs:157` (`LongName`) writes
`-rw-r--r--` for every file; the `ATTRS` permissions Surl sends for a file (find where `SftpReply`
or the attributes encoder sets them, typically `0100644`) are fixed too. ADR-0054 justified this by
"the store has no permissions", which BL-2321 and BL-2323 contradict. BL-2322 adds the read-only
flag to `ContentDirectoryEntry` and `ContentEntryStatus`.

Upstream case 613 (tests/data/test613 at curl-8_21_0, imported under
`Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/test613`): `test613.pl prepare`
makes one file read-only, and the `<datacheck>` expects its line as `-r-???????`. That case also
needs its precheck played (BL-2341) before it can pass.

Stand-in: no store, event or fault change.

## Acceptance criteria

- [x] A `SftpSessionTests` test shows `READDIR` of a directory with one read-only and one writable file from an in-memory store returning `longname`s starting with the ADR's mode and `-rw-r--r--`.
- [x] Tests show `STAT`, `LSTAT`, `FSTAT` and `READDIR` `ATTRS` permissions for the read-only file carrying the ADR's value (no `0200`, `0020`, `0002` bits).
- [x] Directories keep `drwxr-xr-x` and their permissions, asserted by an existing or new test.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

SftpReply.LongName and WriteAttributes use IsReadOnly: -r--r--r-- and 0100444 (ADR-0054 amendment 2). Tests in SftpSessionTests.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. SFTP longname and ATTRS show a read-only file as -r--r--r-- / 0100444
