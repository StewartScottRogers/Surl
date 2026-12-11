---
id: BL-2703
title: Decide the WireGuard peer's design
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0219-the-wireguard-peer.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2703 — Decide the WireGuard peer's design

## Goal

ADR-0219 designs a user-space WireGuard peer, `Surl.Extended.Protocol.WireGuard`. It answers a client's handshake on UDP, carries the tunnel's IP packets, and serves the instance's own servers (HTTP first) to TCP connections made inside the tunnel, as curl's user-space `--wireguard` needs.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. Waiting on it: `wireguard-fetch-through-a-wireguard-tunnel`, with its C# twin (the peer as a `SurlServerOptions` listener) and its agent twin (the peer as a `start_server` listen URL).

Oracle: specification (ADR-0210):
- the WireGuard whitepaper (Donenfeld, "WireGuard: Next Generation Kernel Network Tunnel", sections 5.4 (messages), 5.4.6 to 5.4.7 (cookies), 5.4.6 (replay) and 6 (timers));
- the Noise Protocol Framework revision 34 (`Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s`);
- RFC 7693 (BLAKE2s);
- RFC 7748 (X25519);
- RFC 8439 (ChaCha20-Poly1305);
- RFC 791, RFC 768 and RFC 9293 for the inner packets.

Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--wireguard`; it is the Curl port's.

Hand-built pieces (root `CLAUDE.md`), each in its own library:
- `Cryptography/Surl.Cryptography.Blake2s.UnitLibrary`;
- `Cryptography/Surl.Cryptography.Noise.UnitLibrary` (on the existing `Surl.Cryptography.Curve25519`, `ChaCha20` and `Poly1305`);
- `Protocols/Proxy/Surl.TunnelIp.UnitLibrary`, a user-space IPv4, UDP and passive TCP endpoint.

## Acceptance criteria

- [x] `ADR-0219-the-wireguard-peer.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the libraries above and their ADR-0002 decision 3 table rows (amended there);
  - the extended listen scheme and default port (`SURL_EXTENSIONS=0` turns it off);
  - the folder (`Protocols/Proxy/`).
- [x] The ADR decides the key options: the peer's private key (file, or generated from the seedable random source with its public key printed on the status line), each allowed client's public key and preshared key, and the tunnel addresses. It also decides their exit codes and refusals.
- [x] The ADR decides how tunnel TCP connections reach the instance's servers: the peer is a listener source for the composed servers by inner address and port, so no protocol server changes. It also decides which inner ports serve which listen URLs.
- [x] Stand-in:
  - what the event stream shows (handshake as login judged, each inner exchange as an exchange);
  - which faults apply (drop handshakes, delay packets);
  - determinism (ephemeral keys and counters from the seeded source);
  - the Curl port as an `Integration` client, which ADR-0210 decision 2 answers: yes for a kind C server, asserting the handshake and carried packets on the event stream only, never the tunnelled http (name the test class).
- [x] The ADR names the `SurlServerOptions` reach, `start_server`'s reach and the `wireguard` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0210 decided: the Curl port may be an Integration client of the WireGuard peer (kind C), tunnel only; criterion adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Decided in ADR-0219; filed BL-2788 to BL-2793.
- 2026-12-11: Doing -> Done. ADR-0219 decides the WireGuard peer; BL-2704 to BL-2714 adjusted, BL-2787 to BL-2792 filed.
