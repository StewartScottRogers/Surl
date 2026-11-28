---
id: BL-2172
title: Search only newly read bytes for the line feed in the NATS control-line reader
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2172 — Search only newly read bytes for the line feed in the NATS control-line reader

## Goal

Reading a long control line sent in small pieces costs time in proportion to its length, not to its length squared.

## Context

Found in review of BL-2150 (2026-11-28). In `NatsControlLineReader`, `TryTakeLine` searches the whole unfinished line for the line feed after every read, and `FillAsync` copies the buffer onto itself when `start` is 0. A large `--max-line` allowed this already; `--max-line 0` widens it. Only the head and idle timeouts bound it. Remember how far the search got and skip the copy when there is nothing to move. Behaviour does not change.

## Acceptance criteria

- [x] `TryTakeLine` searches only bytes not searched before, and a `NatsControlLineReaderTests` test reads two lines whose line feeds arrive in later reads than their first bytes.
- [x] `FillAsync` copies nothing when `start` is 0.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests -warnaserror` is clean and the fast tests pass.

## Notes

- The reader keeps `searched`, a count from `start` rather than a buffer index, so moving the pending bytes to the front of the buffer leaves it valid. Taking a line or a payload resets it.
- Verified 2026-11-28: solution build with `-warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests pass, `NatsControlLineReader` at 100% line and branch coverage. No behaviour change, so no Integration run and no ADR.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The NATS control-line reader searches each byte for the line feed once and copies nothing when there is nothing to move
