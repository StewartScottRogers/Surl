---
id: BL-2230
title: State in ADR-0052 Amendment 1 that the 552's write deadline is built
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-29
completed: 2026-12-02
---
# BL-2230 — State in ADR-0052 Amendment 1 that the 552's write deadline is built

## Goal

ADR-0052 Amendment 1 says its item 3, the one-second write deadline on an over-limit upload's `552`, is built, with no sentence left that calls it future work.

## Context

BL-2211 built item 3 and could not edit the ADR: BL-2158 was in `Doing` with `Documentation/Planning/Decisions` in its `touches`. Two places in `Documentation/Planning/Decisions/ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md` are now stale: the paragraph under item 4 ("BL-2211 is to build item 3 (until then `552` is written like any other reply)") and, under "What a test sees (stand-in)", "(the last row once BL-2211 is built)". The code is `FtpProtocolServer.TryWriteWithinLimitReplyDeadlineAsync` and `FtpCommandResponder.ReplyToALimitAsync`.

## Acceptance criteria

- [x] Amendment 1 says BL-2211 built item 3.
- [x] Neither `is to build item 3` nor `once BL-2211 is built` appears in the ADR.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. ADR-0052 Amendment 1 now says BL-2211 built the 552 write deadline (item 3)
