---
id: BL-3046
title: Seed, reset, snapshot, restore and observe the memcached items
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3045]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitTests]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3046 — Seed, reset, snapshot, restore and observe the memcached items

## Goal

The memcached library lets its items be seeded, read, listed, reset, snapshotted and restored from outside the protocol, and reports each change with the ID of its exchange.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow what `RedisKeyspace`, `RedisKeyspaceJournal`, `RedisKeyspaceSnapshot` and `RedisKeptSeeds` do, as ADR-0234 adapts it. This task is inside the library; the next ones wire it up.
- A reset returns the items to their seeds. A restored item keeps its flags and expiry.

## Acceptance criteria

- [x] Tests cover seeding, reading, listing in pages, resetting to the seeds, and a snapshot restored after changes, flags and expiry included.
- [x] Tests show one change published for each item a command changes, naming its exchange, and none for a command that changes nothing.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Memcached.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- 2026-12-27 (BL-3043): build to ADR-0234 decisions 8 and 11. The events carry the store name `memcached` (a `StoreName`, no `StoreKind`). A delayed flush publishes its one `Deleted` when the items go. The `cas` counter never goes back; reset and restore drop a pending flush; statistics are not reset.

- 2026-12-27 (BL-3046) built. `new MemcachedItems(timeProvider, events, maxUploadBytes)`; `SeedItem`, `ReadItem`, `ListItems`, `Reset`, `TakeSnapshot`, `Restore`, `MemcachedItems.StoreName`. Each client operation takes the exchange ID; a change is noted under the item lock and published after it.
- 2026-12-27 (BL-3046), where ADR-0234 does not say: a `flush_all` that finds only expired items publishes nothing; a delayed flush that is due is published by the next command, seed, reset or restore, while a read, listing, snapshot or `ItemCount` sees the items gone and publishes nothing; a seed takes the next `cas` number; a reset gives the kept seeds new ones and does not add them to `total_items`; a reset or restore drops expired items without a `Deleted`; `gat` naming a key twice sets and publishes its expiry once; a seed's value limit is 1 MiB whatever `--max-filesize` says (decision 11).

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The memcached items can be seeded, read, listed, reset, snapshotted and restored, and each change is published with its exchange ID.
