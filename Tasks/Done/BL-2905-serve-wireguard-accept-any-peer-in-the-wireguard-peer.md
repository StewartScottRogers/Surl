---
id: BL-2905
title: Serve --wireguard-accept-any-peer in the WireGuard peer
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2713]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests, Application/Surl.Composition.UnitLibrary/WireGuardTunnelComposition.cs, Application/Surl.Composition.UnitTests/WireGuardTunnelCompositionTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2905 — Serve --wireguard-accept-any-peer in the WireGuard peer

## Goal

`--wireguard-accept-any-peer` lets any client key open a tunnel, with its inner addresses unchecked, and writes `surl: warning: --wireguard-accept-any-peer lets any client open a tunnel`; today `WireGuardTunnelComposition.ReadKeys` refuses it at start (exit 2).

## Context

ADR-0219 decision 3. BL-2713 composed the peer from `--wireguard-peer` clients only: `WireGuardProtocolServer` judges an unknown key `UnknownPeer`, and `WireGuardTunnel` routes by the fixed client list. The peer needs an accept-any mode in which an unlisted client gets a `WireGuardPeer` with no preshared key and no address restriction, and the tunnel learns which client an inner address belongs to (from the source of its packets) so that packets leaving the stack reach it. Then remove `AcceptAnyPeerRefusal` and its test, and write the warning in `WriteLooseningWarning`. Both libraries stay at 100% line and branch coverage.

## Acceptance criteria

- [x] A test initiator whose key no `--wireguard-peer` lists handshakes and fetches a file through the tunnel with the option, and is refused without it.
- [x] The option's constant warning is written from info up, and `AcceptAnyPeerRefusal` is gone.
- [x] The `wireguard` `--aihelp` prose no longer says the option is refused.
- [x] Build clean, fast tests green, touched libraries at 100% line and branch coverage.

## Notes

BL-2905: `WireGuardProtocolServer.AcceptsAnyPeer` (init) and `WireGuardTunnel`'s `acceptAnyPeer` argument; the tunnel learns an unlisted client's inner address from packet sources (capped at 4096). `AcceptAnyPeerRefusal` is now `AcceptAnyPeerWarning`. A client with a preshared key cannot use the mode (the peer has none for an unlisted key).

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --wireguard-accept-any-peer is served: an unlisted client handshakes with no preshared key, the tunnel learns its inner address, the warning is written from info up, and the refusal is gone
