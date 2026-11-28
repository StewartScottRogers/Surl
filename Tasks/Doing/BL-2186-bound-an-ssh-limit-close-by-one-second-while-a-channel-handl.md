---
id: BL-2186
title: Bound an SSH limit close by one second while a channel handler write is stalled
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2186 — Bound an SSH limit close by one second while a channel handler write is stalled

## Goal

An SSH connection closed for a limit sends or gives up on its `DISCONNECT` and closes within one second of the violation, even while a channel handler's write is stalled. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run, and this finding is less certain than the others filed with it. In `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshProtocolServer.cs`, the server awaits `SshConnectionProtocol.EndChannelsAsync()` (every channel handler returning) before `WriteDisconnectAsync`, whose own write is bounded by `DisconnectWriteDeadline`. A handler stalled in a write may therefore delay a limit's close past one second. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the wait for the handlers, bytes queued ahead, the `DISCONNECT` and any completion of writes; no abort. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose channel data write never completes shows a packet past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection.
- [ ] An exchange-log note says the deadline passed, asserted by that test, or Notes records that the bound already holds and no production code changed.
- [ ] The existing disconnect and channel tests still send the same bytes and close as before.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
