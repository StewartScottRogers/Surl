---
id: BL-2941
title: Correct the WireGuard and Surl.TunnelIp documents that call finished work later or filed
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary/WireGuardTunnel.cs, Protocols/Proxy/Surl.TunnelIp.UnitLibrary/ITunnelPacketSink.cs, Protocols/Proxy/Surl.TunnelIp.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.TunnelIp.UnitLibrary/TunnelEndpoint.cs, Documentation/Planning/Decisions/ADR-0219-the-wireguard-peer.md]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2941 — Correct the WireGuard and Surl.TunnelIp documents that call finished work later or filed

## Goal

The WireGuard and Surl.TunnelIp documents describe what exists now, state the one routing order the code uses, and carry no task-number tracking of finished work.

## Context

Verified 2026-12-17:
- `Surl.Extended.Protocol.WireGuard.UnitLibrary/CLAUDE.md` line 7 says "the options and the composition are later tasks' (BL-2712, BL-2713)"; both exist (WireGuardTunnelComposition, BL-2714). Line ~37 describes routing as "the client whose address is the destination, else the first client with no address", which omits the learned-address step.
- The true order is `WireGuardTunnel.RouteOf`: (1) a listed client whose address is the destination, (2) a client learned from an accepted unlisted peer's source address, (3) the first listed client with no address. State it once, in the same words, in that `CLAUDE.md`, the `WireGuardTunnel` class summary (lines 8-14) and the `ITunnelPacketSink.Send` doc in `Surl.TunnelIp.UnitLibrary`.
- "`mode=cookie` (`FaultRule` has no `mode` yet)" is still true; keep it, outside any "so far" wording.
- `ADR-0219` lines ~113, 139, 172, 288 say IPv6, UDP and TLS inside the tunnel are future filed tasks; they shipped as BL-2790 (UDP), BL-2791 (IPv6), BL-2792 (TLS).
- `Surl.TunnelIp.UnitLibrary/CLAUDE.md` line 3 and the `TunnelEndpoint.cs` summary ("as far as BL-2708 to BL-2710 and BL-2791 build it") track tasks instead of stating what the endpoint does.
No behaviour changes.

## Acceptance criteria

- [x] The three places above state the same three-step routing order and match `RouteOf`.
- [x] WireGuard `CLAUDE.md` no longer calls the options or composition later work, and keeps the `mode=cookie` statement.
- [x] ADR-0219 gains an Amendment 1 (Decided by Claude under Stewart's delegation) saying IPv6, UDP datagram listeners and TLS shipped, with the three task IDs, and the future-tense lines point at it.
- [x] `TunnelEndpoint.cs` and `Surl.TunnelIp.UnitLibrary/CLAUDE.md` line 3 are present-tense with no "as far as BL-n builds" wording.
- [x] `dotnet build -warnaserror` of the WireGuard and TunnelIp libraries is clean.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. WireGuard and TunnelIp documents state the one routing order and no longer track finished work; ADR-0219 Amendment 1
