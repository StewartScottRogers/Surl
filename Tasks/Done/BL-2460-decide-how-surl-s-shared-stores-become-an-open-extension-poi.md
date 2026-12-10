---
id: BL-2460
title: Decide how Surl's shared stores become an open extension point and record it in ADR-0200
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2460 — Decide how Surl's shared stores become an open extension point and record it in ADR-0200

## Goal

`Documentation/Planning/Decisions/ADR-0200-*.md` decides, "Decided by Claude under Stewart's delegation", how
a new protocol family (SQL, document, git, calendar, chat, time series) adds a shared store by adding code, never
by editing a central switch, and BL-2461 to BL-2495 build exactly what it decides.

## Context

Today the stores are closed:

- `StoreKind` (`Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreKind.cs`, 13 members) and `StoreChange`
  (`StoreChange.cs`, 19 members) are enums. `StoreChangedEvent.Store` and `.Change` carry them and
  `WriteMembers` writes them with `ISurlEventMemberWriter.Choice(string, Enum)`.
- The hosts enumerate them: `Surl.Control`'s `ControlStoreNames` (`Enum.GetValues<StoreKind>()`, snake_case),
  `Surl.Mcp`'s `StoreArguments` and `EventToolFilter`, and `Surl.Api`'s `SurlServer.ResetAsync`/`SnapshotAsync`/
  `RestoreAsync(IReadOnlyCollection<StoreKind>, ...)`, `SurlSnapshot.Stores`, `SurlEventQuery.Store`,
  `SurlSeedRefusedException.Store` and `ExchangeFacts`.
- `Application/Surl.Composition.UnitLibrary/ComposedStores.cs` (926 lines) takes one constructor parameter per
  store and has per-store seed, read and list members. `ServiceState`, `ComposedProtocolServices` and
  `Surl.Api`'s `SurlProtocolServices` hold one typed property per store, so a test's own protocol server
  (`SurlServerOptions.ProtocolServers`, ADR-0124 decision 2) cannot bring its own store.
- Load order and `.surl/<name>` persistence are hard-coded in `SurlServerComposition.LoadServiceStateAsync`.
- The seed of the open design is already there: the internal
  `ComposedStoreRegistration(StoreKind, ResetAsync, TakeSnapshotAsync)` and its registration classes
  (`RedisKeyspaceStoreRegistration`, `LdapDirectoryStoreRegistration`, `DnsZoneStoreRegistration`,
  `Amqp0ExchangeStoreRegistration`, `KafkaBrokerStoreRegistration`, `Mqtt5SessionStoreRegistration`,
  `OciTokenStoreRegistration`, `McpSessionStoreRegistration`, `S3UploadStoreRegistration`,
  `AzureStagedUploadStoreRegistration`, `GcsStagedUploadStoreRegistration`, `OciUploadStoreRegistration`,
  combined by `SameKindStoreRegistrations`).

Read ADR-0100 (stores, its "Loaded in one order" bullet), ADR-0124 decisions 2 and 3 and its 2026-11-27
amendment (the thirteen-store order), ADR-0158, ADR-0159, ADR-0164 (reads and the `store` filter spelling),
ADR-0167, ADR-0170, ADR-0171 (how event kinds were opened without switches, the model to follow) and ADR-0195
(chosen stores, mail agreeing with the accounts).

**The two orders as the code runs them today.** Whole-instance reset and snapshot follow ADR-0124's 2026-11-27
amendment: content, mail, bus, accounts, proxy accounts, TLS-SRP accounts, keyspace, directory, exchanges,
producers, sessions, zones, uploads. Loading at start does not follow ADR-0100's text ("content first, then mail,
then the bus, then object metadata"): `SurlServerComposition.LoadServiceStateAsync` loads the message bus, then
the mail store, then the LDAP directory, then the object metadata index, then the DNS zones, and
`ComposeUnderTheLockAsync` loads the AMQP 0-9-1 exchanges after the servers are composed. Behaviour wins, so the
ADR keeps the code's load order (the first malformed file reported stays the same) and records the mismatch with
ADR-0100 as an amendment to ADR-0100.

The ADR decides, at least:

1. **`StoreName`.** An open value type in `Surl.Protocol.Abstractions` that replaces `StoreKind` as the key
   everywhere. Its validation rule (snake_case: lowercase ASCII letters, digits and single underscores, starting
   with a letter; a maximum length), its equality, its text, and what becomes of `StoreKind`. Its well-known
   names are today's 13 snake_case spellings exactly (`content`, `mail`, `bus`, `accounts`, `keyspace`,
   `directory`, `zones`, `exchanges`, `sessions`, `producers`, `uploads`, `proxy_accounts`, `tls_srp_accounts`),
   so no host answer changes. The migration has to go one project pair at a time and build green after each step
   (BL-2462 to BL-2466), so the ADR says how `StoreKind` call sites keep compiling meanwhile, for example a
   conversion from each `StoreKind` member. It also weighs source and binary compatibility for consumers of the
   published `Surly.Surl.Api` package (ADR-0187).
2. **`ISurlStore`.** A public contract in `Surl.Protocol.Abstractions` with its name, reset, snapshot (with its
   restore), its byte count against `MaxSnapshotBytes`, load and save under `<data directory>/.surl/<name>`
   through an `IStoreFolder` seam (no `Surl.Content` reference), and its declared dependencies. It states what a
   store on disk refuses, as ADR-0124 decision 3 does today.
3. **Dependencies and order.** Each store declares the stores it depends on, and the load order and
   reset/snapshot order are derived from those declarations by a stable topological sort, ties broken by
   registration order. The built-in declarations reproduce both of today's orders exactly. A cycle and an
   unknown dependency are refused. The mail store follows the accounts (ADR-0195 decision 4) as a declared
   relationship, with what that relationship runs after a reset or restore.
4. **The registry.** An explicit, AOT-safe store registry in `Surl.Composition` (no reflection, no scanning)
   that replaces the typed store properties, with typed lookup `GetStore<T>()` on `ComposedProtocolServices` and
   `SurlProtocolServices`. `SurlServerOptions.Stores.Add(...)` sits beside `ProtocolServers.Add(...)`, with its
   record's shape, and a composition seam `AdditionalStores` sits beside `AdditionalProtocolServers`. It says
   what is refused at `StartAsync` (a well-known or duplicate name, a missing dependency) and with which
   exception. It also states the change to ADR-0124 decision 2's "Stores are not replaceable" bullet: new stores
   may be added, built-in ones still not replaced.
5. **Operations as data.** Store operation descriptors (operation name, seed/read/list kind, typed arguments, a
   result written through a member writer as `ISurlEventMemberWriter` does). How `ComposedStores` runs one by
   store and operation name, and the refusals for an unknown store, an unknown operation or a bad argument. The
   control endpoint's generic routes, the generic `surl-mcp` tools, and the `Surl.Api` member, each with exact
   names, JSON shapes and error answers. The command-line and `-K` option that seeds any registered store at
   start (its name, its item grammar per ADR-0101 decision 3, its `OptionArgumentType`, its categories, and the
   `SurlExitCode` of a refused seed). The existing per-store routes, tools and typed `Surl.Api` facades stay
   unchanged.
6. **`StoreChangeName`.** The open counterpart of `StoreChange`, carried on `StoreChangedEvent.Change`, and
   `SurlEventQuery`'s filters by any store name and by change name. The event JSON written by every host stays
   byte-identical for every built-in store and change.

## Acceptance criteria

- [x] `Documentation/Planning/Decisions/ADR-0200-*.md` exists, is marked "Decided by Claude under Stewart's delegation", and has one numbered decision for each of the six points above, naming the public types and members with their signatures.
- [x] The ADR states both of today's orders as above, the declarations that reproduce them, and that a well-known store name, an event's JSON and every existing route, tool, option and `--aihelp` text stay unchanged unless a named decision says otherwise.
- [x] The ADR has a "Work" table mapping its decisions onto BL-2461 to BL-2495 by ID. Where it decides something a task body does not say, it says so in that row, so the task's lane follows the ADR.
- [x] ADR-0124 gains an amendment section for decision 2's "Stores are not replaceable" bullet, and ADR-0100 gains one recording the load order the code runs, each pointing to ADR-0200.
- [x] `Documentation/Planning/Decisions/README.md`'s index has the ADR-0200 row, and the ADR-0100 and ADR-0124 rows name the amendments.
- [x] The ADR names no NuGet package and no threshold change. It rests on the code and earlier ADRs only, so no upstream curl or Curl port measurement is cited.

## Notes

- Stand-in: this is the extension point for the "Open for extension" and "Composable" principles in the root
  `CLAUDE.md`. A cross-protocol test with a custom store is proven by BL-2494.
- If ADR-0200 is taken by the time this runs, use the next free number and correct the references in
  BL-2461 to BL-2495 with a Log line in each.

- Filed BL-2496 and BL-2497 (the `change` filter on the control endpoint and `surl-mcp`, decided in ADR-0200 decision 6). Notes added to BL-2461 to BL-2495 as Log lines; BL-2464, BL-2468, BL-2471, BL-2486, BL-2492 and BL-2493 have acceptance criteria changed to match the ADR.

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ADR-0200 decides how the shared stores become an open extension point, amends ADR-0100 and ADR-0124, files BL-2496 and BL-2497 and aligns BL-2461 to BL-2495
