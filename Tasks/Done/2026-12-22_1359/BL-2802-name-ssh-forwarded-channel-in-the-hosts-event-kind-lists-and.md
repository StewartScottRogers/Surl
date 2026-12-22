---
id: BL-2802
title: Name ssh_forwarded_channel in the hosts' event-kind lists and add an SSH-client end-to-end forwarding test through Surl.Api
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2666]
touches: [Application/Surl.Control.UnitLibrary/ControlEventKinds.cs, Application/Surl.Control.UnitTests/ControlEventKindsTests.cs, Application/Surl.Mcp.UnitLibrary/EventToolFilter.cs, Application/Surl.Mcp.UnitTests, Application/Surl.Api/SurlEventKind.cs, Application/Surl.Api.UnitTests/SurlServerTests.TcpForwarding.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Application/Surl.Api.UnitTests, Application/Surl.Api/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2802 — Name ssh_forwarded_channel in the hosts' event-kind lists and add an SSH-client end-to-end forwarding test through Surl.Api

## Goal

The hosts name the `ssh_forwarded_channel` event kind (`ControlEventKinds.Known`, `EventToolFilter.AllKinds`, `SurlEventKind`, beside BL-2789's `TunnelSessionEvent`), and a test drives a real SSH client through a composed `Surl.Api` bastion to a loopback echo listener.

## Context

Found in BL-2666 (ADR-0051 Amendment 3 decision 7). `SshForwardedChannelEvent` came from BL-2664. BL-2666 could not include the relay test its criterion asked for: the only SSH test client (`SshTestTransportClient`, `SshTestKeyExchangeClient`, `SshTestPacketProtection`) is internal to `Surl.Protocol.Ssh.UnitTests`, so `Surl.Api.UnitTests` has no way to open a `direct-tcpip` channel. Decide where a shared test client lives (a test-support library, a new `.UnitTests`-only project, or linked sources), then use it from `SurlServerTests.TcpForwarding.cs`.

## Acceptance criteria

- [x] `ssh_forwarded_channel` is in each of the three event-kind lists, with tests.
- [x] A test in `Surl.Api.UnitTests` starts an `sftp` instance with `AllowTcpForwarding`, opens a `direct-tcpip` channel through the fake listener to a loopback echo listener and relays bytes both ways.
- [x] Build is clean with -warnaserror, fast tests pass, `Surl.Api` stays at 100% line and branch coverage.

## Notes

- Shared client decision (2026-12-12): linked sources, not a new project. `Surl.Api.UnitTests` links `SshTestTransportClient`, `SshTestKeyExchangeClient`, `SshTestPacketProtection`, `SshTestChaCha20Poly1305`, `SshTestExchange`, `SshTestKeys` and `SshTestPipeConnection` from `Surl.Protocol.Ssh.UnitTests` (`<Compile Include Link>`, as `WireGuardTestClient` is), and `Surl.Protocol.Ssh.UnitLibrary` makes its internals visible to `Surl.Api.UnitTests`. A test-support project would have needed solution, naming and ADR work for seven internal files. `SshTestTransportClient.OpenAsync` is split so `RunFirstKeyExchangeAsync` runs the exchange against a server a listener already serves.
- `SshForwardedChannelEvent`, `SshForwardedChannelPhase` and `SshForwardedChannelEnd` moved from `Surl.Protocol.Ssh.UnitLibrary` to `Surl.Protocol.Abstractions.UnitLibrary` (namespace `Surl.Protocol.Abstractions`, like `TunnelSessionEvent`): `Surl.Control.UnitLibrary` references only the abstractions and the control endpoint's `Known` list is pinned against the abstractions' exported `SurlEvent` records, so the kind could not be named while the record sat in the SSH library. Their test moved with them.
- `ssh_forwarded_channel` added to `ControlEventKinds.Known`, `EventToolFilter.AllKinds` and `SurlEventKind.SshForwardedChannel`.


## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ssh_forwarded_channel is named in the control, MCP and Api event-kind lists, and an SSH client relays bytes through a composed sftp bastion to a loopback echo listener
