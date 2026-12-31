---
id: BL-3048
title: Seed, read and list memcached items through Surl.Api, Surl.Mcp and the control endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3047]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests, Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3048 — Seed, read and list memcached items through Surl.Api, Surl.Mcp and the control endpoint

## Goal

A test seeds memcached items before a client connects and reads and lists them afterwards, without speaking memcached, from .NET, an agent or any other language.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- ADR-0234 decides the names and shapes. The existing key surface only grows: every current call and answer for Redis keys stays as it is.
- Follow `SurlServerKeys`, `SurlRedisKey`, `ComposedStores.Keyspace` and `ComposedControlTarget`.
- `Surl.Api` is a published package: check its public surface tests and XML documentation.

## Acceptance criteria

- [x] Tests through `Surl.Api`, `Surl.Mcp` and the control endpoint each seed an item with flags and an expiry, read it over memcached, change it over memcached, and read the change back from outside.
- [x] The existing Redis key tests pass unchanged.
- [x] The help and `--aihelp` control text describes the new calls, and the completeness tests pass.
- [x] Each production library changed was measured and keeps 100% line and branch coverage.

## Notes

- 2026-12-27 (BL-3043): the names and shapes are ADR-0234 decision 11: store operations `set_item`, `read_item`, `list_items`; `SurlServer.MemcachedItems`; `SurlServerOptions.MemcachedItems`; `start_server`'s `memcached_items`. No new `surl-mcp` tool and no new control route: both reach the items through the store operations, so `Surl.Control` may need only tests.

- 2026-12-27 (BL-3048) built. The control endpoint and `run_store_operation` needed no code; `Surl.Control` and `Surl.Composition` are unchanged, and the control endpoint's end-to-end test is in `Surl.Api.UnitTests` (`SurlServerTests.MemcachedItems.cs`). `--seed memcached:set_item` is proved there too.
- 2026-12-27 (BL-3048), where ADR-0234 does not say: a bad key, value or expiry is `ArgumentException` from `Surl.Api` (`bad_request` on the control endpoint), as for Redis keys, and a bound or no memcached URL is the store's refusal; a `list_items` or `ListAsync` pattern is matched as its UTF-8 bytes, so a non-ASCII pattern finds a UTF-8 key; `read_item` of an absent key is refused `No such key.`.
- 2026-12-27 (BL-3048): also outside `touches`: `Documentation/Product/Requirements.md` (FR-105), `Application/Surl.Mcp/README.md`. `Documentation/Conformance/Extended/Memcached.md` was left to BL-3051.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. Memcached items are seeded, read and listed through Surl.Api, Surl.Mcp, the control endpoint and --seed.
