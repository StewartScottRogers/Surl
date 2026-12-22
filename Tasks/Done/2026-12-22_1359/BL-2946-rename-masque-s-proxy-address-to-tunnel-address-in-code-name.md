---
id: BL-2946
title: Rename MASQUE's proxy address to tunnel address in code names and doc comments
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Cli.UnitLibrary, Documentation]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2946 — Rename MASQUE's proxy address to tunnel address in code names and doc comments

## Goal

The MASQUE library's code names and doc comments say "tunnel address", the glossary's canonical term, wherever they now say "proxy address", with no behaviour change.

## Context

BL-2943 made "tunnel address" canonical (Glossary, "MASQUE and IP tunnels"); the WireGuard library and `Surl.TunnelIp` already use it, while `Surl.Extended.Protocol.Masque.UnitLibrary` says "proxy address" in about 30 doc comments and in `MasqueIpSettings.ProxyAddress`, `ProxyAddressV6` and the `IsTunnelHost` docs. One concept, one name. Public option names (`--masque-address`, `--masque-client-address`) and `SurlServerOptions` members are never renamed (configuration only grows). Keep the README, CLAUDE.md and ADR-0216 wording in step (an ADR amendment, not an edit of decisions). Rename `ProxyAddress` and `ProxyAddressV6` only if every reference in `Surl.Composition` and the tests can move in the same diff; otherwise change doc comments only and say so in Notes.

## Acceptance criteria

- [x] No doc comment or identifier in `Surl.Extended.Protocol.Masque.UnitLibrary` or its tests says "proxy address" for the tunnel's own address.
- [x] The Glossary row "proxy address" is updated to say the code now uses "tunnel address".
- [x] `dotnet build Surl.slnx -warnaserror` is clean and the Masque and Composition fast tests pass.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. MASQUE code names, doc comments, README, glossary and ADR-0216 (Amendment 4) say tunnel address; no behaviour change
