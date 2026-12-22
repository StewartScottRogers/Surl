---
id: BL-2943
title: Add the MASQUE and tunnel vocabulary to the glossary and pick one term for a tunnel's own address
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2943 — Add the MASQUE and tunnel vocabulary to the glossary and pick one term for a tunnel's own address

## Goal

`Documentation/Wiki/Glossary.md` defines the MASQUE and tunnel vocabulary once, with one canonical term for a tunnel's own address.

## Context

The glossary has no entry for any of these (grep 2026-12-17). Add, each checked against the code: MASQUE, CONNECT-UDP, CONNECT-IP, capsule, listen URL inside a tunnel, cryptokey routing, accept-any-peer (`--wireguard-accept-any-peer`), and `Surl.TunnelIp` passive TCP. Sources: `Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary` (`MasqueTunnelListeners.IsTunnelHost` says "proxy address"), `Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary` (`TunnelListenerFactory`, which says tunnel address), ADR-0216, ADR-0219. "Proxy address" (MASQUE) and "tunnel address" (WireGuard) name the same idea, the address the instance answers at inside the tunnel. Decide under Stewart's delegation: record both, name one canonical, and say which project uses which; do not rename code in this task (file a rename task and name it in Notes if you judge one worthwhile). Glossary rule: one concept, one name.

## Acceptance criteria

- [x] Glossary entries exist for the nine terms above, each one to three sentences and true of the code.
- [x] One entry says "proxy address" and "tunnel address" are the same thing and names the canonical term.
- [x] Any code rename judged worthwhile is filed as a separate task and its ID is in Notes; otherwise Notes says none.
- [x] Alphabetical or existing ordering of the glossary is kept.

## Notes

Added a "MASQUE and IP tunnels" section to the Glossary (before Authentication) with MASQUE, CONNECT-UDP, CONNECT-IP, capsule, tunnel address, proxy address, listen URL inside a tunnel, cryptokey routing, accept-any-peer and passive TCP. Canonical term: "tunnel address" (used by Surl.TunnelIp, ADR-0219 and --wireguard-address; "proxy" misleads for WireGuard). Rename of MASQUE's code names filed as BL-2946; options are never renamed. The glossary's sections are topical, so the new section is topical and its rows alphabetical-free, in reading order.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. The Glossary defines the MASQUE and tunnel vocabulary; tunnel address is canonical; rename filed as BL-2946
