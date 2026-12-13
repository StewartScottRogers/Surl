---
id: BL-2802
title: Name ssh_forwarded_channel in the hosts' event-kind lists and add an SSH-client end-to-end forwarding test through Surl.Api
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2666]
touches: [Application/Surl.Control.UnitLibrary/ControlEventKinds.cs, Application/Surl.Control.UnitTests/ControlEventKindsTests.cs, Application/Surl.Mcp.UnitLibrary/EventToolFilter.cs, Application/Surl.Mcp.UnitTests, Application/Surl.Api/SurlEventKind.cs, Application/Surl.Api.UnitTests/SurlServerTests.TcpForwarding.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2802 — Name ssh_forwarded_channel in the hosts' event-kind lists and add an SSH-client end-to-end forwarding test through Surl.Api

## Goal

The hosts name the `ssh_forwarded_channel` event kind (`ControlEventKinds.Known`, `EventToolFilter.AllKinds`, `SurlEventKind`, beside BL-2789's `TunnelSessionEvent`), and a test drives a real SSH client through a composed `Surl.Api` bastion to a loopback echo listener.

## Context

Found in BL-2666 (ADR-0051 Amendment 3 decision 7). `SshForwardedChannelEvent` came from BL-2664. BL-2666 could not include the relay test its criterion asked for: the only SSH test client (`SshTestTransportClient`, `SshTestKeyExchangeClient`, `SshTestPacketProtection`) is internal to `Surl.Protocol.Ssh.UnitTests`, so `Surl.Api.UnitTests` has no way to open a `direct-tcpip` channel. Decide where a shared test client lives (a test-support library, a new `.UnitTests`-only project, or linked sources), then use it from `SurlServerTests.TcpForwarding.cs`.

## Acceptance criteria

- [ ] `ssh_forwarded_channel` is in each of the three event-kind lists, with tests.
- [ ] A test in `Surl.Api.UnitTests` starts an `sftp` instance with `AllowTcpForwarding`, opens a `direct-tcpip` channel through the fake listener to a loopback echo listener and relays bytes both ways.
- [ ] Build is clean with -warnaserror, fast tests pass, `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
