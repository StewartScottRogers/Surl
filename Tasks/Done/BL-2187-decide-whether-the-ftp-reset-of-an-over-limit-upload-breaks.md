---
id: BL-2187
title: Decide whether the FTP reset of an over-limit upload breaks ADR-0006 section 5
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions, Record-CurlExchange.ps1]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2187 — Decide whether the FTP reset of an over-limit upload breaks ADR-0006 section 5

## Goal

A decision record says whether the FTP server may reset the data connection of an upload past `--max-filesize`, or must close it gracefully.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. `FtpCommandResponder.AnswerUploadResult` (`Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary`) calls `DataConnectionUploadStream.AbortConnection` on `ContentUploadResult.TooLarge` (the `out-of-space` fault takes the same path). ADR-0052 decision 8 says the server "closes the data connection" and its `451` item says "reset", while ADR-0006 section 5 says surl never resets a connection for a limit. Choose a named exception in ADR-0006 or a graceful close, by the standing rules; measure pinned upstream curl 8.21.0 with `Record-CurlExchange.ps1` before pinning any behaviour (ADR-0052 row 17 has the earlier measurement, exit 70). Record it as an amendment or a new ADR marked "Decided by Claude under Stewart's delegation". Edit no code here. Stand-in: the record says what a test with a client that keeps sending, or stops reading, observes.

## Acceptance criteria

- [x] An ADR or amendment under `Documentation/Planning/Decisions`, marked "Decided by Claude under Stewart's delegation", states reset or graceful close for an FTP upload past the limit, with the rejected choice and why.
- [x] ADR-0006 section 5 (or its header's amendment list) and ADR-0052 agree with it, and the decisions index is current.
- [x] Any curl behaviour it relies on is measured from pinned upstream curl, with version and command line stated.
- [x] If code must change, the implementation tasks are filed, their IDs are in this task's Log, and BL-2189's `depends-on` lists them; otherwise the Log says no code changes.

## Notes

- Decided: graceful close, no exception to ADR-0006 section 5 (ADR-0052 Amendment 1). Pinned curl 8.21.0
  exits 55 after a reset for any upload it is still sending and never reads the `552`; it exits 70 after a
  graceful close when it finishes within the two-second lingering close. A client slower than that still gets
  55; accepted, because an unbounded discard would let a peer push bytes past the limit until `--max-time`.
- The resumed run found a clean tree: the cut-off run had left no work.
- `Record-CurlExchange.ps1` added to `touches`: `-FtpMaxUploadBytes` could not choose reset or graceful close,
  so `-FtpUploadCapClose` and `-FtpUploadLingerMilliseconds` were added. No task in `Doing` names the script.
- Beyond the question asked, the amendment also gives the `552` section 5's one-second write deadline (the FTP
  server writes it with none), as BL-2196 and its siblings do for other refusals.
- The reset after a file-system failure (`451`, ADR-0052 decision 8 item 5) is not a limit and is unchanged.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Code must change. Filed BL-2201 (FTP server) and BL-2202 (pinned-curl proof); both added to
  BL-2189's `depends-on`.
- 2026-11-28: Doing -> Done. ADR-0052 Amendment 1 decides an over-limit FTP upload closes its data connection gracefully, never with a reset; BL-2201 and BL-2202 build and prove it.
