---
id: BL-2331
title: List a read-only file with mode -r--r--r-- in FTP LIST
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2322, BL-2328]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2331 — List a read-only file with mode -r--r--r-- in FTP LIST

## Goal

An FTP `LIST` line for a file the content store holds read-only shows the mode BL-2320's ADR amendment of ADR-0052 gives (expected `-r--r--r--`), and a writable file keeps `-rw-r--r--`.

## Context

`Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpListingFormat.cs:39` (`LongLine`) writes
`-rw-r--r--` for every file. ADR-0052 justified the fixed mode by "the store has no permissions",
which the read-only refusals of BL-2321 and BL-2328 contradict. BL-2322 adds the read-only flag
to `ContentDirectoryEntry`. Check `MLSD`/`MLST` facts too (`perm=` if Surl writes it): a read-only
file must not claim `w`; follow the ADR.

Audit evidence (2026-12-03, HEAD a5f4b331f): a read-only file in the data directory listed as
`-rw-r--r--` over FTP.

Stand-in: none of the store, events or faults changes; a test that marks a file read-only through
`Surl.Api` (BL-2333) sees it in the listing.

## Acceptance criteria

- [x] An `FtpListingFormatTests` test shows `LongLine` for a read-only file entry starting with the ADR's mode and for a writable one with `-rw-r--r--`; directories keep `drwxr-xr-x`.
- [x] An `FtpListingTests` test lists a directory with one read-only and one writable file from an in-memory store and asserts both lines.
- [x] `MLSD`/`MLST` facts for a read-only file match the ADR, pinned by a test (or the Notes say Surl writes no `perm` fact).
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; existing `RecordedListingTests` still pass unchanged.

## Notes

LongLine takes the mode from ContentDirectoryEntry.IsReadOnly; single-file LIST now carries ContentFileStatus.IsReadOnly. Surl writes no perm fact in MLSD/MLST (ADR-0198), pinned by a test.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: LIST of a single named file takes the flag from ContentFileStatus (decision 5).
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. FTP LIST shows a read-only file as -r--r--r--; writable keeps -rw-r--r--; MLSD/MLST write no perm fact
