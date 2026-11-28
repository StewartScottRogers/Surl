---
id: BL-2187
title: Decide whether the FTP reset of an over-limit upload breaks ADR-0006 section 5
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2187 — Decide whether the FTP reset of an over-limit upload breaks ADR-0006 section 5

## Goal

A decision record says whether the FTP server may reset the data connection of an upload past `--max-filesize`, or must close it gracefully.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. `FtpCommandResponder.AnswerUploadResult` (`Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary`) calls `DataConnectionUploadStream.AbortConnection` on `ContentUploadResult.TooLarge` (the `out-of-space` fault takes the same path). ADR-0052 decision 8 says the server "closes the data connection" and its `451` item says "reset", while ADR-0006 section 5 says surl never resets a connection for a limit. Choose a named exception in ADR-0006 or a graceful close, by the standing rules; measure pinned upstream curl 8.21.0 with `Record-CurlExchange.ps1` before pinning any behaviour (ADR-0052 row 17 has the earlier measurement, exit 70). Record it as an amendment or a new ADR marked "Decided by Claude under Stewart's delegation". Edit no code here. Stand-in: the record says what a test with a client that keeps sending, or stops reading, observes.

## Acceptance criteria

- [ ] An ADR or amendment under `Documentation/Planning/Decisions`, marked "Decided by Claude under Stewart's delegation", states reset or graceful close for an FTP upload past the limit, with the rejected choice and why.
- [ ] ADR-0006 section 5 (or its header's amendment list) and ADR-0052 agree with it, and the decisions index is current.
- [ ] Any curl behaviour it relies on is measured from pinned upstream curl, with version and command line stated.
- [ ] If code must change, the implementation tasks are filed, their IDs are in this task's Log, and BL-2189's `depends-on` lists them; otherwise the Log says no code changes.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
