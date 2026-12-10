---
id: BL-2483
title: Move the Redis keyspace, LDAP directory and DNS zone operations out of ComposedStores into their registrations
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2483 — Move the Redis keyspace, LDAP directory and DNS zone operations out of ComposedStores into their registrations

## Goal

The Redis keyspace, LDAP directory and DNS zone registrations describe their seed, read and list operations as data,
and `ComposedStores`' keyspace, directory and zone members remain only as one-line forwards.

## Context

ADR-0200 decision 5, ADR-0158 and its Amendment 1, ADR-0164 decision 9. Sources in `ComposedStores.cs`: `ReadKey`,
`ListKeys`, both `SeedKeyAsync` overloads (`keepOnReset`), `SeedZoneAsync` (both), `ListZoneApexes`, `ReadZone`,
`ReadDirectoryLdif` and `SeedEntriesAsync` (both), with the `redisKeyspace`, `dnsZones` and `ldapServer` fields.
Targets: `RedisKeyspaceStoreRegistration.cs`, `DnsZoneStoreRegistration.cs`, `LdapDirectoryStoreRegistration.cs`.
Operation names are as ADR-0200 gives them (for example `set_key`, `read_key`, `list_keys`, `add_zone`, `read_zone`,
`list_zones`, `add_entries`, `read_ldif`). A store not held because no listen URL serves it is still refused as
today (ADR-0158 Amendment 1).

The remaining stores (exchanges, producers, sessions, uploads) describe no operation: no host seeds them (FR-061).

## Acceptance criteria

- [x] `ComposedStores` keeps only one-line forwards for the members listed above, and no `redisKeyspace`, `dnsZones` or `ldapServer` field.
- [x] Every existing keyspace, zone and directory test in `Surl.Composition.UnitTests` passes unchanged.
- [x] A test runs each of the three stores' operations through BL-2478's generic call and shows the same result, events and refusals as the typed member, `keepOnReset` included.
- [x] A test shows the description lists no operation for `exchanges`, `producers`, `sessions` or `uploads`.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test seeds Redis, LDAP and DNS through the same generic call as any new store.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `set_key`, `read_key`, `list_keys` (keyspace), `add_entries`, `read_ldif` (directory), `add_zone`, `read_zone`, `list_zones` (zones); `keepOnReset` is the flag argument `keep_on_reset`.
- 2026-12-09: Backlog -> Deferred. Split into BL-2501, BL-2502, BL-2503 so the keyspace, directory and zones move in parallel on disjoint files (coordinator request 2026-12-09); its operation-less-stores check moved to BL-2478 and its no-field check to BL-2484; close with close-split once all are Done
- 2026-12-09: Split into BL-2501, BL-2502, BL-2503 (restated alone so close-split reads only the parts, since the line above names two tasks that are not parts).
- 2026-12-09: Deferred -> Done. Closed by its parts, all Done: BL-2501, BL-2502, BL-2503
