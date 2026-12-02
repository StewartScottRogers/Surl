# ADR-0195 — The hosts reset, snapshot and restore a chosen set of stores

- **Status:** Accepted
- **Date:** 2026-11-29
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-29, in BL-2076.
- **Builds on:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decision 3,
  [ADR-0158](ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md),
  [ADR-0159](ADR-0159-which-broker-held-state-a-reset-snapshot-and-restore-of-the-message-bus-cover.md),
  [ADR-0167](ADR-0167-what-a-reset-snapshot-and-restore-do-with-in-progress-object-uploads-and-the-oci-and-mcp-servers-tokens.md),
  [ADR-0170](ADR-0170-how-the-coaps-pre-shared-keys-the-proxy-accounts-and-the-tls-srp-accounts-are-judged-published-and-controlled.md),
  [ADR-0185](ADR-0185-the-mail-store-reaches-an-account-added-while-the-server-runs-and-retires-one-removed.md),
  ADR-0032 (secure by default) and ADR-0099 (the hosts and `Surl.Composition`).
- **Amends:** ADR-0124 decisions 3, 7 and 8 (the three hosts' reset, snapshot and restore take an optional set of
  stores), ADR-0167 Amendment 4 (points 1, 3 and 4: once built, a host can reset the sessions store alone) and
  ADR-0185 (an operation on one of the mail store and the accounts needs `ComposedStores` to join them, decision 4).
- **Acted on by:** BL-2291, BL-2292, BL-2293, BL-2287, BL-2288, BL-2289 and BL-2290 (decision 9). None is built on 2026-11-29.

## Context

FR-061 says a test resets, snapshots and restores the stores "one at a time or all together" through `Surl.Api`,
`surl-mcp` and the control endpoint. Read from source on 2026-11-29, not run:

- `SurlServer.ResetAsync`, `SnapshotAsync` and `RestoreAsync`, the `surl-mcp` tools `reset_server`,
  `snapshot_server` and `restore_server` (which call them), and `ComposedControlTarget` behind `POST /v1/reset`,
  `POST /v1/snapshots` and `POST /v1/snapshots/{id}/restore` act on every store the instance holds.
- `ComposedStores.ResetAsync(StoreKind, ...)` and `TakeSnapshotAsync(StoreKind, ...)` act on one store, and
  `RestoreAsync` puts back what its snapshot holds. No host calls the first two, and `ComposedStores` is not a
  supported programming interface (ADR-0099 decision 1).
- With `--directory` the content store, the mail store, the message bus, the AMQP 0-9-1 exchanges and the uploads
  refuse; with a share on disk and no `--directory`, the content store and the uploads do. The content store is
  first in the order, so a host's reset changes nothing and no snapshot can be taken. No public reset therefore
  reaches any store, the accounts, Redis keyspace, LDAP directory, DNS zones, Kafka producers and sessions held
  in memory included (ADR-0167 Amendment 4, point 4, handed this question here).
- `ComposedStores.ResetAsync(StoreKind.Accounts, ...)` changes the account book only. The mail store learns of an
  account through `AddAccount` and `RemoveAccount` (ADR-0185), so after an accounts reset alone an account added at
  run time would keep its mailbox and a removed one that is back would stay retired. A mail reset alone would leave
  an account added at run time with no mailbox.

No upstream curl measurement applies: these are test-control surfaces, and no byte a protocol server sends
changes (ADR-0003).

## Decision

### 1. The hosts gain it; FR-061 keeps the claim

A stand-in is **controllable**: a test resets the one thing it dirtied without losing what the rest of its fixture
seeded, and a server that mounts a real directory can still be returned to a known state in everything it holds in
memory. The machinery is already in `Surl.Composition`, and the change only adds to the configuration model. FR-061
states the unbuilt part as intent until the tasks of decision 9 land.

### 2. A host names a set of stores

A reset, snapshot or restore takes an optional **set** of `StoreKind` values. One store is a set of one.

- **Absent** means every store, exactly as today: the same stores, order, events, refusals and results.
- The named stores are taken in `ComposedStores.RegisteredStoreOrder` (a restore: the order the snapshot holds
  them), whatever order they are named in. A name given twice counts once.
- An **empty** set is refused. It never means "every store" and never means "nothing".
- A store the instance does not hold is refused before anything changes:
  `<Store>: This instance does not hold this store.` The first such store in `StoreKind` declaration order is named.
  Which stores are held is unchanged: content, mail, bus and accounts always; the rest only when composed or served
  (ADR-0158 Amendment 1, ADR-0167, ADR-0170).
- A restore may name stores. Each must be in the snapshot, else nothing changes:
  `<Store>: The snapshot does not hold this store.` With none named, a restore puts back every store the snapshot
  holds, as today.
- Only the named stores change, with the one exception of decision 4. Each publishes what it publishes in a
  whole-instance operation, and no other store publishes.

### 3. A store on disk

A named store that is on disk refuses as it does today, naming itself, and a reset or restore leaves the named
stores before it done. Nothing is skipped silently. A set that names no store on disk succeeds.

| Store (`StoreKind`) | Refuses with `--directory` | Refuses with a share on disk only |
| --- | --- | --- |
| `Content`, `Uploads` | yes | yes |
| `Mail`, `Bus`, `Exchanges` | yes | no |
| `Accounts`, `ProxyAccounts`, `TlsSrpAccounts`, `Keyspace`, `Directory`, `Zones`, `Producers`, `Sessions` | no | no |

So with disk a test resets, snapshots and restores any of the last row's stores. A directory or zones loaded from
`--directory` are in-memory copies (ADR-0158 decision 6), and nothing here writes to the data directory except the
mail owner of decision 4.

### 4. The mail store keeps agreeing with the accounts

When an operation resets or restores **exactly one** of `Mail` and `Accounts`, `ComposedStores` then makes the mail
store's reached owners agree with the account book. With both, or neither, nothing extra happens, so a
whole-instance operation is unchanged.

`ComposedStores` keeps two name sets: **configured**, the account book's user names when it is made, and **ever
held**, those plus every name given to `AddAccount` since. Before the step it records the **mail-eligible** names:
those of `accounts.ForScheme(s).UserNames` for each `s` in `Account.MailSchemes`. Immediately after that store's
step succeeds, and before any later store, for each non-empty name ever held:

1. if the book holds it now and it is mail-eligible or configured: `MailboxStore.AddOwner(name)`;
2. else, if the book does not hold it now, or it was mail-eligible before the step: `MailboxStore.RetireOwner(name)`;
3. else nothing.

A failure of this is reported as the `Mail` store's. `AddOwner` and `RetireOwner` work on a store on disk, so an
accounts reset works with `--directory`. What a test sees:

- After an accounts reset or restore, an account that is gone has no mail view (its mail is kept, ADR-0185 decision
  2), and one that is back reaches its mail again. A mailbox that has to be made publishes `Created`, as an added
  account's does.
- After a mail reset or restore, an account added at run time that the book still holds has an `INBOX` (empty and
  new when the operation dropped its owner, publishing `Created` after the `Reset` or `Restored`), and a
  configured account removed at run time stays without a mail view.
- One limit is accepted: an account added at run time that may log in on no mail scheme, removed and then brought
  back by an accounts restore alone, keeps an empty mail view until the mail store is reset or restored too.

### 5. Other related stores are named together, never added for the caller

No other store follows another. A set changes what it names, so a test that wants a group names the group:

| Stores | What naming only some leaves |
| --- | --- |
| `Content`, `Uploads` | `Content` alone leaves upload sessions open, holding their slots, while their staged files are replaced |
| `Bus`, `Exchanges`, `Sessions`, `Producers` | `Bus` alone leaves exchange bindings, MQTT 5 sessions and Kafka producer state as they were |

### 6. The sessions

`Sessions` stays one store: the MQTT 5 sessions, the OCI tokens and the MCP OAuth state and HTTP sessions. Naming it
revokes every token of ADR-0167 and works with disk, so it ends a `--user-ldap` directory user's tokens without
holding that name in the account book. It is not split by server or by user.

### 7. Snapshots

A snapshot of a set holds those stores alone. It is the same opaque, in-memory object a whole snapshot is: no file,
no serialised shape, so no format to keep compatible. `MaxSnapshotBytes` (256 MiB) bounds the stores it holds
together. It restores only into its instance. On `surl-mcp` and the control endpoint it takes the next ID of the one
`p<n>` sequence and counts toward the same newest 4. Result shapes do not change.

### 8. The members

Store names on `surl-mcp` and the control endpoint are those the event `store` filter already takes: `content`,
`mail`, `bus`, `accounts`, `keyspace`, `directory`, `zones`, `exchanges`, `sessions`, `producers`, `uploads`,
`proxy_accounts`, `tls_srp_accounts`.

**`Surl.Composition`**, `ComposedStores` (new members; the existing ones keep their signatures):

```csharp
public Task ResetAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken);
public Task<ComposedSnapshot> TakeSnapshotAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken);
public Task RestoreAsync(ComposedSnapshot snapshot, IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken);
```

`ArgumentNullException` for a null set or snapshot, `ArgumentException` for an empty set or another instance's
snapshot, `ComposedStoreException` (an `InvalidOperationException`) for decision 2's two refusals and a store's own.
`ResetAsync(StoreKind, ...)` and `TakeSnapshotAsync(StoreKind, ...)` stay, follow decision 4, and still throw
`ArgumentOutOfRangeException` for a store not held.

**`Surl.Api`** (new members; `cancellationToken` defaults to `default`):

| Member | Does |
| --- | --- |
| `SurlServer.ResetAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken)` | resets the named stores |
| `SurlServer.SnapshotAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken)` | returns a `SurlSnapshot` of them |
| `SurlServer.RestoreAsync(SurlSnapshot snapshot, IReadOnlyCollection<StoreKind> stores, CancellationToken)` | restores the named stores from it |
| `SurlSnapshot.Stores` (`IReadOnlyList<StoreKind>`) | the stores it holds, in the order taken (the internal property of that name is renamed) |

The exceptions are `ComposedStores`'; the refusals surface as `InvalidOperationException`. The overloads without a
set are unchanged.

**`surl-mcp`:** `reset_server`, `snapshot_server` and `restore_server` each gain the optional property `stores`: an
array of the names above, `minItems` 1, absent meaning every store (`restore_server`: every store the snapshot
holds). An unknown name or an empty array is refused by the schema; the two refusals of decision 2 and a store's own
are `isError: true` with their text. Results are unchanged. The tool descriptions say that only the named stores
change, that mail follows the accounts (decision 4), and that a restore puts back the stores its snapshot holds.

**Control endpoint:** `POST /v1/reset`, `POST /v1/snapshots` and `POST /v1/snapshots/{id}/restore` each gain the
optional query key `stores`: names separated by commas, e.g. `POST /v1/reset?stores=accounts,sessions`. Absent means
as above. An empty value, an empty element or an unknown name is `400 bad_request` naming the key and the allowed
names, judged before the snapshot is looked up; decision 2's refusals and a store's own are `409 conflict`. The key
given twice is `400`, as every key is. Answers are unchanged. A `surl` without this decision refuses the key with
`400` and resets nothing. `IControlTarget.ResetAsync`, `SnapshotAsync` and `RestoreAsync` each gain a parameter
`IReadOnlyCollection<StoreKind>? selectedStores` before the cancellation token, `null` meaning as absent.

**The command line** gains no option, and `--control` is as before.

### 9. The work

| Task | Builds |
| --- | --- |
| BL-2291 | `ComposedStores`' three members and decision 4 |
| BL-2292 | `Surl.Api`'s members |
| BL-2293 | the `surl-mcp` tool arguments |
| BL-2287 | the control endpoint's `stores` query key |
| BL-2288 | `--aihelp` and manual text, the `--user-ldap` sentence on ending tokens among it |
| BL-2289 | a pinned upstream curl proof of an accounts-only reset on a `--directory` server |
| BL-2290 | the root README, wiki, glossary and FR-061 |

## Security

Nothing a protocol peer may do widens. A test or control client names a subset of what it could already do whole,
and `--control` stays off until asked for, and warned. One reach is new: with disk, an accounts reset now returns the
accounts to their state at start while the server runs. Where an account added since then was the only one a scheme
ever had, anonymous reads there are open again (ADR-0132 amendment 5). That is how the operator started the server,
and it happens only when the reset is asked for.

## Alternatives considered

- **Drop the claim from FR-061.** Rejected: it leaves a server with a mounted directory with no reset at all, and a
  test that dirtied one store paying for all of them.
- **One store per call.** Rejected: two related stores would be two operations, a one-store snapshot of each would
  use two of the four kept, and a set of one covers it.
- **A sessions-only reset and nothing else** (ADR-0167 Amendment 4's narrow question). Rejected: the same gap holds
  for every store held in memory.
- **Make a whole-instance reset skip the stores on disk.** Rejected: a caller who asked for everything would be told
  it happened when it had not.
- **Add related stores to a set without being asked** (`content` bringing `uploads`). Rejected: the operation would
  do more than its name, and with disk the added store could refuse what was asked.
- **Refuse `accounts` or `mail` unless both are named.** Rejected: the mail store refuses on disk, so an accounts
  reset there would be impossible.
- **A path for each store** (`POST /v1/reset/{store}`) **or a JSON body.** Rejected: neither carries a set as
  simply as one query key, and both change what today's request accepts more than a key does.

## Consequences

- A test controls one store, or a few, on all three hosts, with disk too for what is held in memory.
- ADR-0167 Amendment 4's statement that no public surface resets the sessions store alone stays true until BL-2292,
  BL-2293 and BL-2287 land.
- The reset, snapshot and restore requests only grow; every existing call behaves as before.
