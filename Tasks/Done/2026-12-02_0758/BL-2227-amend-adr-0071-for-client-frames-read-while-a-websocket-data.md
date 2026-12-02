---
id: BL-2227
title: Amend ADR-0071 for client frames read while a WebSocket data frame is written
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2216]
touches: [Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-29
completed: 2026-12-02
---
# BL-2227 — Amend ADR-0071 for client frames read while a WebSocket data frame is written

## Goal

ADR-0071 says when the `ws` and `wss` server reads client frames as the code does since BL-2216: also while a data frame of a file or listing is being written.

## Context

ADR-0071 decision 4 says client frames "are read between surl's frames and answered as decision 6 says". BL-2216 reads and acts on them during a file or listing data frame too, so that a frame or message past `--max-message` starts ADR-0006 section 5's one-second `CLOSE` 1009 deadline while a write stalls. BL-2216 could not edit the ADR: BL-2158, then in Doing, touched `Documentation/Planning/Decisions`. The behaviour is in `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketExchange.cs` (class remarks and `AnswerFramesReadDuringAsync`) and BL-2216's Notes.

## Acceptance criteria

- [x] A new dated amendment of ADR-0071, marked "Decided by Claude under Stewart's delegation", states that client frames are read while a file or listing data frame is written, up to the first `PING`; that the `PING` and the frames behind it are left until the write ended, and unanswered after the message's last data frame; and that no frame is read while a `PONG` or an echo is written.
- [x] The amendment states that a `CLOSE` or protocol error read during a data frame decides surl's `CLOSE`, even during the last one; that a client still sending frames meanwhile is not idle (ADR-0006 section 1) and the maximum duration still ends its exchange; and why reading stops at a `PING` (the order decision 6 answers frames in).
- [x] Decision 4's sentence about client frames points to the amendment.

## Notes

Decided by Claude under Stewart's delegation: added Amendment 3 to ADR-0071 and a pointer in decision 4. Documentation only; behaviour taken from BL-2216 and WebSocketExchange.cs.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. ADR-0071 Amendment 3 states client frames are read while a data frame is written
