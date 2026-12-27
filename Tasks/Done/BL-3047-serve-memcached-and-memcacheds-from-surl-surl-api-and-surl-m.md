---
id: BL-3047
title: Serve memcached and memcacheds from surl, Surl.Api and Surl.Mcp
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3046]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary/TlsSchemes.cs, Foundation/Surl.Protocol.Abstractions.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Console.UnitTests, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitTests, Conformance/Surl.Conformance.CurlPort.UnitTests]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3047 — Serve memcached and memcacheds from surl, Surl.Api and Surl.Mcp

## Goal

`surl memcached://` and `surl memcacheds://` start the server, from the command line, `Surl.Api` and `Surl.Mcp`, with the items registered as a store that resets and snapshots with the others.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow how `redis` and `rediss` are registered: `ExtendedProtocolServers`, `ExtendedSchemeDefaultPorts` (11211 for both), `RedisKeyspaceStoreRegistration`, `FaultReplyShapes`, and the TLS schemes. `SURL_EXTENSIONS=0` turns both off.
- `memcacheds` needs `--cert` or `--self-signed`, else exit 58.
- The scheme needs its `HelpCategories` row, topic paragraphs and an example (root `CLAUDE.md`), in the same change.
- `Conformance/Surl.Conformance.CurlPort.UnitTests` is touched only if a completeness test there lists every scheme.

## Acceptance criteria

- [x] Composition tests show both schemes on port 0, their default port, login required by default, and every refusal with its exit code and message.
- [x] A `Surl.Api` test and a `Surl.Mcp` test each start the server, store an item over TCP and over TLS, and read it back.
- [x] A test shows the items resetting and restoring with the other stores, and Redis keys on the same instance untouched by them.
- [x] The `--aihelp` completeness tests and `RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` pass with the memcached topic.
- [x] Each production library changed was measured and keeps 100% line and branch coverage.

## Notes

- 2026-12-27 (BL-3043): `memcacheds` also needs its entry in `Foundation/Surl.Protocol.Abstractions.UnitLibrary/TlsSchemes.cs` (ADR-0234 decision 1), which this task's `touches` does not list; its test may need the row too. Composition builds the second login policy of decision 5 and passes `AllowsAnonymous`. The store `memcached` is registered after the keyspace, only when a memcached URL is served (decision 11).
- 2026-12-27 (BL-3045): `MemcachedServer` is built. When registering it, also add a `PeerDisclosureTests` class to `Surl.Extended.Protocol.Memcached.UnitTests` (`UsesPlantedPeerSecrets` in its csproj; a refused login, bad lines and `stats`, and a throwing fault plan) and its row in `PeerDisclosureCoverageTests`: the class cannot exist before a row, and a row needs a registered scheme. Add that test project to `touches`.
- 2026-12-27, from BL-3045: pass `MemcachedServer` its options (`AllowsAnonymous`, `AllowsPlaintextAuth`), the login policy, a second policy over the same accounts (anonymous use off, plain-text logins allowed, no fault plan), the shared `MemcachedItems` and the `TimeProvider`. Both schemes need rows in `Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs` (ADR-0234 decision 9).
- 2026-12-27, from BL-3045: add a `PeerDisclosureTests` class to the memcached test project together with its row in the composition table that `EveryDisclosureTestClassInTheRepository_IsNamedInChecked` checks. It could not land earlier, because a row needs a registered scheme.

- 2026-12-27 (BL-3047): wired. One `MemcachedServer` for both schemes (`ExtendedProtocolServers.ComposeMemcachedServer`), one `MemcachedItems` per instance (`ComposedProtocolServices.RegisterMemcachedItems()`), store `memcached` after the keyspace (`MemcachedItemsStoreRegistration`).
- 2026-12-27 (BL-3047), ADR observation: ADR-0006 section 5 gives a limit refusal one second to be written; ADR-0234 and the library had no deadline for the refusal of a login data block past 16384 bytes (the connection-limit refusal already had its write bounded). `MemcachedServer.LimitRefusalWriteDeadline` (1 s) now bounds it, so the library and its CLAUDE.md changed, outside `touches`, with `Surl.Composition.Stores`' and the other documents named below.
- 2026-12-27 (BL-3047): also outside `touches`: `README.md`, `Documentation/Product/Product-Overview.md`, `Documentation/Product/Requirements.md` (FR-105), `Documentation/Conformance/Extended/Memcached.md` (D1-1), `Application/Surl.Api/README.md`.
- 2026-12-27 (BL-3047), for BL-3048: give `MemcachedItemsStoreRegistration.For` its `Operations` (`set_item`, `read_item`, `list_items`); reach the items with `ComposedProtocolServices.RegisterMemcachedItems()`; add `SurlServer.MemcachedItems` and the start-time seeds; then update `MemcachedOptionsSection` in the manual, `AiHelpProse.Memcached.cs`, the `Surl.Api` README paragraph on the store and, if wanted, the `e.g.` store lists in `Surl.Mcp.UnitLibrary` (`StoreArguments`, `EventToolFilter`).

- 2026-12-27 (BL-3047), measured line / branch: Cli.Help, Cli, Composition.Stores, Composition, Extended.Protocol.Memcached and Protocol.Abstractions each 100 / 100, 0 failing members. The `Surl.Api` test pins the self-signed certificate; the `Surl.Mcp` test takes any.
## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. surl, Surl.Api and Surl.Mcp serve memcached and memcacheds; all acceptance criteria verified
