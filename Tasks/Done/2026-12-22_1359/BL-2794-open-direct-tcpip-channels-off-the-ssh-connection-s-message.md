---
id: BL-2794
title: Open direct-tcpip channels off the SSH connection's message loop
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2664]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshConnectionProtocol.Forwarding.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshForwardedChannelRun.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2794 — Open direct-tcpip channels off the SSH connection's message loop

## Goal

While one `direct-tcpip` channel is connecting to its destination (up to 10 s) or waiting out a `delay` fault, the SSH connection's other channels keep reading and answering.

## Context

BL-2664 (ADR-0051 Amendment 3) runs the origin connect and the `delay` fault on the connection's message loop, in `SshConnectionProtocol.Forwarding.cs`. Its lane reported that this holds up every other channel's reads on the same connection while one channel connects. A test that forwards to a slow destination, or injects `delay`, would see its SFTP or shell channel on the same connection stall too, and that is not what the fault asked for. RFC 4254 section 7.2 lets the server answer `CHANNEL_OPEN_CONFIRMATION` or `CHANNEL_OPEN_FAILURE` later, so the open can finish off the loop.

## Acceptance criteria

- [x] The origin connect and a `delay` fault for a `direct-tcpip` open run off the message loop. The open is answered with `CHANNEL_OPEN_CONFIRMATION` or `CHANNEL_OPEN_FAILURE` (reasons 2 and 4 as today) when they finish.
- [x] A unit test on `TimeProvider` holds one channel's connect open and shows a second channel on the same connection still exchanging data.
- [x] Channel ids, window accounting and `SshForwardedChannelEvent` order stay as BL-2664 pinned them; the existing SSH tests pass unchanged.
- [x] `Surl.Protocol.Ssh.UnitLibrary` stays at 100% line and branch coverage, with complexity of at most 10.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. direct-tcpip opens connect and wait out delay faults off the message loop; a pending open holds its place toward the ten
