# ADR-0200 — The shared stores are an open extension point, keyed by store name

- **Status:** Accepted
- **Date:** 2026-12-09
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09, in BL-2460.
  The direction comes from Stewart's principles of 2026-11-05, "Open for extension" and "Composable" (root
  `CLAUDE.md`, "Surl is a stand-in for tests"): a new protocol family (SQL, document, git, calendar, chat, time
  series) adds its shared store by adding code, never by editing a central switch.
- **Builds on:** [ADR-0100](ADR-0100-the-stores-synergetic-protocols-share-files-mail-the-message-bus-and-accounts.md)
  (the stores, their load), [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 2 and 3 and its 2026-11-27
  amendment (extension points; the thirteen-store order),
  [ADR-0158](ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md),
  [ADR-0159](ADR-0159-which-broker-held-state-a-reset-snapshot-and-restore-of-the-message-bus-cover.md),
  [ADR-0164](ADR-0164-how-a-test-reads-back-the-mail-store-the-content-store-and-the-message-bus-and-finds-a-store-change-by-name.md) (reads, the `store` filter spelling, bounded bytes),
  [ADR-0167](ADR-0167-what-a-reset-snapshot-and-restore-do-with-in-progress-object-uploads-and-the-oci-and-mcp-servers-tokens.md),
  [ADR-0170](ADR-0170-how-the-coaps-pre-shared-keys-the-proxy-accounts-and-the-tls-srp-accounts-are-judged-published-and-controlled.md),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (how event kinds
  were opened without switches, the model followed here),
  [ADR-0187](ADR-0187-surl-publishes-its-nuget-packages-as-surly-surl-api-and-surly-surl-mcp.md)
  (the published `Surly.Surl.Api`), [ADR-0195](ADR-0195-the-hosts-reset-snapshot-and-restore-a-chosen-set-of-stores.md)
  (chosen stores; mail agrees with the accounts) and ADR-0101 decision 3 (the item grammar).
- **Amends:** ADR-0124 decision 2 (the "Stores are not replaceable" bullet: stores can be added, built-in ones
  still not replaced; see Amendment 2026-12-09 there), ADR-0100 (the load order the code runs, which its text
  states differently; see Amendment 2026-12-09 there) and ADR-0195 decision 4 (the mail store's agreement with the
  accounts becomes a declared relationship, decision 3 below).
- **Acted on by:** BL-2461 to BL-2495, and BL-2496 and BL-2497 (decision 6), as the Work table at the end maps; every
  one of them was built on 2026-12-09. The tasks filed from their reports changed what the decisions say, each in an
  amendment below: BL-2498 to BL-2511 split `ComposedStores` and moved each store's operations and load into its own
  registration (decisions 2 and 5; no amendment, the decisions already say so), BL-2512 (load), BL-2514
  (registration refusal), BL-2515 (dependencies), BL-2516 (an additional store's dependencies), BL-2518
  (`surl-mcp` store names) and BL-2519 (save). Where an amendment changes a decision's text, the text stays and
  carries a "superseded" mark that points to it.

## Context

Read from source on 2026-12-09, not run:

- `StoreKind` (13 members) and `StoreChange` (19) are enums. The hosts enumerate them: `ControlStoreNames`,
  `StoreArguments` and `EventToolFilter`, and `Surl.Api`'s `SurlServer.ResetAsync`, `SnapshotAsync`, `RestoreAsync`,
  `SurlSnapshot.Stores`, `SurlEventQuery.Store`, `SurlSeedRefusedException.Store` and `ExchangeFacts`.
- `ComposedStores` (926 lines) takes one constructor parameter per store and has per-store seed, read and list
  members. `ServiceState`, `ComposedProtocolServices` and `SurlProtocolServices` hold one typed property per store.
  A test's own protocol server (`SurlServerOptions.ProtocolServers`, ADR-0124 decision 2) cannot bring its own store.
- Load order and `.surl/<name>` persistence are hard-coded in `SurlServerComposition.LoadServiceStateAsync`.
- The seed of the open design exists: `DelegateStoreAdapter(StoreKind, ResetAsync, TakeSnapshotAsync)` and its
  registration classes, combined by `SameNameStores`.

**The two orders as the code runs them today.**

- *Reset, snapshot and restore* (ADR-0124's 2026-11-27 amendment): content, mail, bus, accounts, proxy accounts,
  TLS-SRP accounts, keyspace, directory, exchanges, producers, sessions, zones, uploads, each only when the
  instance holds it. A restore puts back the stores its snapshot holds in the order they were taken.
- *Load at start* (`SurlServerComposition.LoadServiceStateAsync`, then `ComposeUnderTheLockAsync`): the message
  bus, the mail store, the LDAP directory, the object metadata index (the content store's persisted part), the DNS
  zones, and, after the servers are composed, the AMQP 0-9-1 exchanges. ADR-0100's text ("content first, then mail,
  then the bus, then object metadata") does not match this. **Behaviour wins**: this ADR keeps the code's order, so
  the first malformed file reported stays the same, and ADR-0100 gains an amendment that says so.

The two orders differ (mail before bus when loading, bus before mail when resetting), so one dependency list cannot
give both. Decision 3 declares two.

## Decision

### 1. `StoreName`, the open key; `StoreKind` stays

`Surl.Protocol.Abstractions` gains

```csharp
public readonly struct StoreName : IEquatable<StoreName>, IComparable<StoreName>
{
    public StoreName(string text);                       // validates; see below
    public static bool TryCreate(string? text, out StoreName name);
    public string Text { get; }                          // "" for default(StoreName)
    public bool IsWellKnown { get; }
    public bool TryGetStoreKind(out StoreKind kind);     // true for the 13 well-known names
    public static implicit operator StoreName(StoreKind kind);
    public static IReadOnlyList<StoreName> WellKnown { get; }   // in StoreKind declaration order
    public static StoreName Content { get; }  /* Mail, Bus, Accounts, Keyspace, Directory, Zones, Exchanges,
                                                 Sessions, Producers, Uploads, ProxyAccounts, TlsSrpAccounts */
    // ==, !=, Equals, GetHashCode, CompareTo, ToString() => Text
}
```

- **Rule.** snake_case: ASCII `a`-`z`, `0`-`9` and `_` only; starts with a letter; an underscore is followed by a
  letter or digit (no double, no trailing underscore); 1 to 32 characters. The constructor throws
  `ArgumentNullException` for `null` and `ArgumentException` (parameter `text`) for any other violation: empty,
  uppercase, leading digit, double or trailing underscore, over 32 characters, non-ASCII.
- **Equality, hash code, `CompareTo` and `ToString` are ordinal** over `Text`. `default(StoreName)` is not a name:
  `Text` is `""`, and every API that takes a store (registry, registration, set members) refuses it with
  `ArgumentException`.
- **Well-known names** are today's 13 spellings exactly, which `JsonNamingPolicy.SnakeCaseLower` gives the
  `StoreKind` members: `content`, `mail`, `bus`, `accounts`, `keyspace`, `directory`, `zones`, `exchanges`,
  `sessions`, `producers`, `uploads`, `proxy_accounts`, `tls_srp_accounts`. No host answer changes.
- **`StoreKind` stays, frozen at its 13 members.** It is the set of built-in stores, no more. A new store never
  gets a member. The implicit conversion keeps every `new StoreChangedEvent(StoreKind.Mail, ...)`,
  `[StoreKind.Mail, StoreKind.Accounts]` and `Assert.AreEqual(StoreKind.Mail, change.Store)` compiling while
  consumers move one project pair at a time (BL-2462 to BL-2466): each of those steps builds green because a
  `StoreKind` converts wherever a `StoreName` is wanted.
- **The `StoreKind` overloads on `ComposedStores` and `IControlTarget`** (internal plumbing, "not a supported
  programming interface", ADR-0099 decision 1) exist only as that bridge. BL-2466, the solution-wide task, deletes
  them. They are not published. *Done: BL-2466 deleted the `StoreKind` overloads of `ComposedStores`, and
  `IControlTarget` has none (it takes `StoreName`s; its `StoreNames` lists the stores the instance holds). Only
  `Surl.Api`'s public `StoreKind` members remain, as the next bullet says; they convert to `StoreName`s themselves
  before they call the composition.*
- **Compatibility of the published `Surly.Surl.Api` package (ADR-0187): the `StoreKind` members stay.** Configuration
  only grows, and removing a public signature is a source and binary break for every test suite that calls it.
  `Surl.Api` therefore *adds* beside, and removes nothing:
  - `SurlServer.ResetAsync`, `SnapshotAsync` and `RestoreAsync` gain overloads taking
    `IReadOnlyCollection<StoreName>`; the `StoreKind` ones stay and forward. A collection expression of
    `StoreKind` members picks the `StoreKind` overload (identity element conversion is better), one holding a
    `StoreName` picks the other; an empty `[]` is ambiguous at compile time, as it was refused (`ArgumentException`,
    ADR-0195 decision 8) at run time anyway.
  - `SurlSnapshot.Stores` (`IReadOnlyList<StoreKind>`) stays and lists the built-in stores the snapshot holds;
    `SurlSnapshot.StoreNames` (`IReadOnlyList<StoreName>`) is new and lists every store, in the order taken.
  - `SurlEventQuery.Store` (`StoreKind?`) stays; `SurlEventQuery.StoreName` (`StoreName?`) is new. Every filter
    given must match, so setting both to different stores matches nothing.
  - `SurlSeedRefusedException.Store` (`StoreKind`) stays and is thrown only for built-in stores; its new
    `StoreName` property holds the same store as a name.
  - The members are documented "kept for compatibility; a store without a `StoreKind` is reached through the
    `StoreName` members". They are not `[Obsolete]`: the `StoreKind` form is still the nicest way to name a built-in
    store in a test.

  The internal `ExchangeFacts`, `SurlEventFacts` and every non-published host library move to `StoreName` alone.

### 2. `ISurlStore`

`Surl.Protocol.Abstractions` gains the public contract. It references no horizontal library (so no `Surl.Content`).

```csharp
public interface ISurlStore
{
    StoreName Name { get; }
    IReadOnlyList<StoreName> Dependencies { get; }          // decision 3
    IReadOnlyList<StoreName> LoadsAfter { get; }            // decision 3; load order only
    IReadOnlyList<StoreAgreement> Agreements { get; }       // decision 3
    string? FolderName { get; }                             // null: never persisted; else .surl/<FolderName>
    Task ResetAsync(CancellationToken cancellationToken);
    Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken);
    Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken);
    Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken);
    object Instance => this;                                // decision 4 (default interface implementation)
    IReadOnlyList<StoreOperation> Operations => [];         // decision 5 (default interface implementation; BL-2477)
}

public sealed record StoreSnapshot(long ByteCount, Func<CancellationToken, Task> RestoreAsync);
public sealed record StoreLoadContext(IStoreFolder Folder, IStoreFolder StateRoot);
public sealed class StoreLoadException(string filePath, string reason) : Exception   // FilePath, Reason
```

- **Reset.** Returns the store to the state it had at start (configured accounts, seeds that asked to be kept),
  publishes what ADR-0124 decision 3 says for the store, never consults the fault plan.
- **Snapshot and restore.** `TakeSnapshotAsync` receives the bytes still free under `MaxSnapshotBytes` and returns
  the store's `StoreSnapshot`: the bytes it holds (`ByteCount`, which `ComposedStores` checks against
  `remainingBytes` and refuses over with the `ComposedStoreException` it throws today) and its own restore, which
  puts back exactly what was taken. The composition pairs the snapshot with the store's name; `ComposedStores`'
  `TakenSnapshot` keeps that pairing and moves to `StoreName` (BL-2462).
- **Refusals.** A store refuses with `InvalidOperationException` (as today); `ComposedStores` wraps it in the
  `ComposedStoreException` that names the store.
- **Load and save** run under `<data directory>/.surl/<FolderName>` through `IStoreFolder`:

  ```csharp
  public interface IStoreFolder
  {
      bool IsDurable { get; }      // false for the in-memory folder and when no --directory is given
      string Description { get; }  // "<data directory>/.surl/<folder>", for refusal texts
      Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken);              // null when missing
      Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken); // temporary name, then replace
      Task DeleteAsync(string path, CancellationToken cancellationToken);                        // missing is not an error
      Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken); // names directly inside, ordinal order
  }
  ```

  A `path` is relative, `/`-separated, with no empty, `.` or `..` segment and no root; any other throws
  `ArgumentException`, so a store cannot leave its folder. `StateRoot` is the `.surl` folder itself, **read-only
  and only for a store that still reads a path older versions used** (the bus reads `mqtt/retained-messages` there,
  ADR-0100): `WriteReplacingAsync` and `DeleteAsync` on it throw `NotSupportedException`. `InMemoryStoreFolder`
  (beside `InMemoryConnection`) is the test double, with `IsDurable` false. The composition's implementation over
  `IContentFileSystem` is `Surl.Composition`'s (BL-2472).
- **A malformed file** makes `LoadAsync` throw `StoreLoadException(filePath, reason)`; the composition turns it
  into the refusal it gives today, `surl: (37) Could not read <file>: <reason>` (`SurlExitCode.CouldNotReadFile`),
  and binds nothing. `<reason>` is the store's own text, as ADR-0031 decision 6 and ADR-0050 decision 7 have it.
- **What a store on disk refuses** (ADR-0124 decision 3, unchanged): a store whose `FolderName` is not `null` and
  that was loaded from a durable folder refuses `ResetAsync`, `TakeSnapshotAsync` and its restore with
  `InvalidOperationException("The <name> store is on disk under <Description>, so it is never reset, snapshotted or restored.")`
  (the text the bus gives today, `<name>` and `<Description>` filled). The built-in refusals keep their present
  words (the content store's and the uploads' refusals for a share on disk included); this sentence is the shape a
  new store follows. A store with a `null` `FolderName` is in memory with or without `--directory` and never refuses.
- **Folder names** are exactly today's paths, so no state on disk moves: `bus` (`.surl/bus`), `mail`, `ldap` for
  `directory`, `objects` for the content store's object metadata index, `dns` for `zones`; the AMQP 0-9-1 exchanges
  keep the folder `Amqp0ExchangeFiles` uses. The other stores have none. A custom store defaults to its name:
  `FolderName` is the store's choice, and `calendar` is conventionally `calendar`. A custom store lives in memory
  until `--directory` is given (BL-2475).
- **No static state:** the registry, the stores and every contract above are per instance.

### 3. Dependencies, load order and reset order

Each store declares:

- `Dependencies`: stores that must come before it in **every** order: load, reset, snapshot and restore. A store
  that refers to another store's data, such as a calendar that refers to accounts, names it here.
- `LoadsAfter`: stores that must load before it, **for loading only**.
- `Agreements`: `StoreAgreement(StoreName Partner, Func<CancellationToken, Task> AgreeAsync)`, the declared
  relationship that replaces the hard-coded mail and accounts check.

**The derivation.** A stable topological sort over registration order: repeatedly take the earliest-registered
store not yet taken whose dependencies are all taken. Reset, snapshot and restore use `Dependencies`; load uses
`Dependencies` and `LoadsAfter`. A chosen set (ADR-0195) runs in the derived order of the stores it names. Refused,
before any listener binds and with the `StoreRegistrationException` of decision 4: a **cycle** (the message lists
the stores in it, in registration order: `The stores depend on each other in a cycle: calendar, notes.`) and an
**unknown dependency** (`The store 'calendar' depends on 'nope', which no store registers.`). `LoadsAfter` and an
agreement's `Partner` are checked the same way. The sort is `StoreOrdering` (internal, `Surl.Composition`, BL-2468).

**The built-in declarations and registration order** reproduce both of today's orders exactly. *The `Dependencies`
column below and the "no `Dependencies` on purpose" sentence after it are superseded by the
[amendment of BL-2515](#amendment-2026-12-09-bl-2515-the-built-ins-declare-their-reset-order-and-an-absent-optional-built-in-is-skipped):
each built-in declares every built-in before it as its `Dependencies`. The `LoadsAfter` column, the `Agreements`
column and the orders are as the code runs them.*

| # (registration) | Store | `Dependencies` | `LoadsAfter` | `Agreements` | Held when |
| --- | --- | --- | --- | --- | --- |
| 1 | `content` | none | `directory` | none | always |
| 2 | `mail` | none | `bus` | partner `accounts` | always |
| 3 | `bus` | none | none | none | always |
| 4 | `accounts` | none | none | none | always |
| 5 | `proxy_accounts` | none | none | none | `-U` or `--proxy-user-file` composes them |
| 6 | `tls_srp_accounts` | none | none | none | TLS-SRP is composed |
| 7 | `keyspace` | none | none | none | a Redis server is composed and a `redis`/`rediss` URL is served |
| 8 | `directory` | none | `mail` | none | an `ldap`/`ldaps` URL is served |
| 9 | `exchanges` | none | `zones` | none | an AMQP 0-9-1 broker is composed |
| 10 | `producers` | none | none | none | a Kafka broker is composed |
| 11 | `sessions` | none | none | none | an MQTT 5, OCI or MCP server is composed |
| 12 | `zones` | none | `content` | none | a DNS server is composed and a `dns` URL is served |
| 13 | `uploads` | none | none | none | an S3, Azure, GCS or OCI server is composed |

- **Reset, snapshot, restore order:** with no `Dependencies`, the derived order is registration order, so
  content, mail, bus, accounts, proxy accounts, TLS-SRP accounts, keyspace, directory, exchanges, producers,
  sessions, zones, uploads (ADR-0124's 2026-11-27 amendment, unchanged), each only when held. The built-ins declare
  no `Dependencies` on purpose: ordering them would change today's order, and "mail follows the accounts" is an
  agreement, not an ordering. *Superseded by the BL-2515 amendment: the built-ins do declare `Dependencies`, and the
  derived order is the same.*
- **Load order,** over all registered stores: bus, mail, accounts, proxy accounts, TLS-SRP accounts, keyspace,
  directory, content, producers, sessions, zones, exchanges, uploads. The six stores that read files appear in
  exactly today's relative order: **bus, mail, directory, content (the object metadata index), zones, exchanges**.
  The `LoadsAfter` chain exists only to pin that order (the first malformed file reported is deterministic and
  unchanged). The AMQP 0-9-1 `exchanges` store exists only once the servers are composed (its broker is built
  then), so a second walk of the same derived order loads it after everything else, as `ComposeUnderTheLockAsync`
  does today. A store that is registered but not held (the directory with no `ldap` URL, the
  zones with no `dns` URL) still loads, as today; "held" decides only whether reset, snapshot and restore reach it.
- **A custom store** declares what it needs. With no declaration it is registered after the built-ins and so
  comes after them in every order, in the order its `Add` calls were made. `Dependencies = [accounts]` puts it
  after the accounts and still after every store registered earlier that nothing orders.
- **The mail agreement (ADR-0195 decision 4, ADR-0185).** The mail store's registration declares
  `StoreAgreement(accounts, <MailOwnerAgreement over the mail store and the accounts>)`. After a reset or a restore
  in which exactly one of the declaring store and its partner was reset or restored (alone, in a chosen set, or
  held alone by a snapshot), `ComposedStores` runs the declaring store's `AgreeAsync` once, after the last store
  of the operation. With both or neither, nothing extra runs. A failure is the `ComposedStoreException` that names
  the declaring store (mail). `ComposedStores*.cs` names neither mail nor accounts for this rule (BL-2470).

### 4. The registry, `GetStore<T>()`, `SurlServerOptions.Stores`, `AdditionalStores`

- **`StoreRegistry`** (public, sealed, `Surl.Composition`, no reflection and no scanning): an ordered list with
  explicit calls. `void Add(ISurlStore store, bool isHeld = true)`, `IReadOnlyList<ISurlStore> Stores` (registration
  order), `ISurlStore? Find(StoreName name)`, `bool IsHeld(StoreName name)`, `T GetStore<T>() where T : class`.
  `Add` throws `StoreRegistrationException` for a duplicate name, a `default` name and a name already used by a
  built-in store.
- **`GetStore<T>()`** finds the one registered store whose `Instance` is a `T` (an `is T` test, no `Type`
  reflection, no `typeof`, `GetType` or `Activator`). A custom store's `Instance` is itself (the default), so
  `GetStore<CalendarStore>()` returns it. A built-in registration returns the domain object its servers use:
  `ContentStore`, `MailboxStore`, `MessageBus`, `LdapServer`, `DnsZones`, `RedisKeyspace`. None gives
  `InvalidOperationException("No registered store is of the requested type.")`, several
  `InvalidOperationException("More than one registered store is of the requested type: <names>.")`.
  `ComposedProtocolServices.GetStore<T>()` and `SurlProtocolServices.GetStore<T>()` forward to it.
- **What leaves the typed properties** (BL-2474): `ComposedProtocolServices.ContentStore`, `MailStore`,
  `MessageBus`, `LdapServer`, `DnsZones` and `RedisKeyspace`, and `ServiceState`'s store properties, become
  `GetStore<T>()`. **These stay typed**, because they are not stores: `ObjectMetadataIndex` (the content store's
  part, which BL-2472 loads through the content registration), `Mqtt5BrokerState`, `CoapObservations` and every other
  non-store service. `Surl.Api`'s public `SurlProtocolServices.ContentStore`, `MailStore` and `MessageBus` stay
  (typed facades are kept) and forward.
- **The composition seam** `SurlServerCompositionSeams.AdditionalStores` sits beside `AdditionalProtocolServers`:
  `record AdditionalStore(StoreName Name, Func<ComposedProtocolServices, ISurlStore> Create)`. The factory runs once
  per start, in list order, **after the built-in stores are built and before any additional protocol server is
  created**, so `Create` may call `GetStore<T>()` for built-in and earlier custom stores and a custom protocol server
  may call it for any. The created store's `Name` must equal `Name`.
- **`SurlServerOptions.Stores`** is `IList<SurlStoreRegistration>`, beside `ProtocolServers`:
  `public sealed record SurlStoreRegistration(StoreName Name, Func<SurlProtocolServices, ISurlStore> Create)`.
  `options.Stores.Add(new SurlStoreRegistration(new StoreName("calendar"), services => new CalendarStore()))`.
- **Refused at `StartAsync`, before anything binds.** The composition throws `StoreRegistrationException`
  (public sealed, `Surl.Composition`, an `InvalidOperationException`; properties `Store`) with these texts:
  `The store name 'mail' is a built-in store's.` (any of the 13 well-known names, held or not),
  `The store 'calendar' is registered twice.`, `The store 'calendar' depends on 'nope', which no store registers.`,
  the cycle text of decision 3, and `The store 'calendar' was created with the name 'notes'.`. `Surl.Api`
  maps each to `ArgumentException` with parameter name `options` and the same text, and a `null` entry in
  `Stores` to the `ArgumentException` that `SurlServerArguments.ThrowIfMisused` gives a `null` protocol server.
  `surl` has no custom stores, so it never sees these.
- **Amendment to ADR-0124 decision 2** ("Stores are not replaceable"): a test **may add** a store; it still may
  **not replace** a built-in one, because the built-ins are the concrete classes several servers share with
  invariants (paths, quotas, UIDs, ADR-0100's rules), and a built-in name is refused above. A test shapes a built-in
  store by seeding, resetting and restoring it (decision 5 and ADR-0124 decision 3). A custom store joins whole-instance
  and chosen-set reset, snapshot and restore, is named by `stores` in ADR-0195's three hosts, and publishes on the
  event stream like any store.

### 5. Operations as data

Each store describes its seed, read and list operations; a host serves any store without knowing it. In
`Surl.Protocol.Abstractions`:

```csharp
public enum StoreOperationKind { Seed, Read, List }
public enum StoreArgumentType { Text, Integer, Flag, Bytes }
public sealed record StoreArgument(string Name, StoreArgumentType Type, bool IsRequired, string Description);
public sealed record StoreOperation(
    string Name, StoreOperationKind Kind, string Description, IReadOnlyList<StoreArgument> Arguments,
    Func<StoreArgumentValues, IStoreResultWriter, CancellationToken, Task> RunAsync);
public readonly record struct StoreArgumentValue   // Text(string) / Integer(long) / Flag(bool) / Bytes(ReadOnlyMemory<byte>)
public sealed class StoreArgumentValues            // Text(name), Integer(name), Flag(name), Bytes(name), IsGiven(name)
{
    public static StoreArgumentValues Check(StoreOperation operation, IReadOnlyDictionary<string, StoreArgumentValue> given);
    public static StoreArgumentValues Parse(StoreOperation operation, IReadOnlyList<KeyValuePair<string, string>> text);
}
public interface IStoreResultWriter   // as ISurlEventMemberWriter: no reflection
{
    void Text(string name, string? value);  void Number(string name, long value);  void Flag(string name, bool value);
    void Bytes(string name, ReadOnlyMemory<byte> value);
    void BeginList(string name);  void BeginItem();  void EndItem();  void EndList();
}
public sealed class JsonStoreResultWriter(Utf8JsonWriter writer) : IStoreResultWriter   // the one JSON writer all hosts share
```

- **Names.** An operation name, an argument name and a member name follow the `StoreName` rule (snake_case).
  Operation names are unique in a store. A `Seed` changes the store, never consults the fault plan and publishes
  `Seeded` (ADR-0124 decision 3); a `Read` or `List` publishes nothing (ADR-0164 decision 3). These are written into
  the XML docs as obligations of an implementation.
- **Arguments** are the typed member's parameters in snake_case (`keepOnReset` is `keep_on_reset`, a `Flag`), a
  stream or byte array is `Bytes`, an enum is `Text` of its snake_case name. `Check` (typed values from a JSON host)
  and `Parse` (text pairs from the command line: `Integer` is a decimal `long`, `Flag` is `true` or `false` and a bare
  key means `true`, `Bytes` is the UTF-8 of the text) refuse with `StoreArgumentException : ArgumentException`:
  `missing required argument 'title'`, `argument 'count' must be an integer` (`a flag`, `text`, `bytes` likewise),
  `unknown argument 'x'`. A JSON host reads a `Bytes` argument and writes a `Bytes` member as a base64 string, and
  bounds a written `Bytes` member as ADR-0164 decision 2 bounds that host's reads.
- **Results** are a JSON object of the members the operation writes, in order, snake_case, `BeginList` an array of
  objects. A result never holds a password or derived credential: the three account stores' lists return names only.
- **Running.** `ComposedStores` gains (BL-2478)
  `IReadOnlyList<StoreDescription> DescribeStores()` (`record StoreDescription(StoreName Store, IReadOnlyList<StoreOperation> Operations)`,
  held stores in registered order, those with at least one operation) and
  `Task RunOperationAsync(StoreName store, string operation, IReadOnlyDictionary<string, StoreArgumentValue> arguments, IStoreResultWriter writer, CancellationToken cancellationToken)`.
  The arguments are checked before the operation runs, so a refusal of the first three below changes nothing.
  Refusals are three public types in `Surl.Protocol.Abstractions`:
  `StoreNotFoundException` (`no store named 'calendar' is held by this instance`, and
  `the store 'calendar' has no operation 'nope'`), `StoreArgumentException` (above) and
  `StoreOperationRefusedException : InvalidOperationException` (the store's own refusal text, for example a quota).
  `ComposedStores` throws these, never a host-specific error.
- **The built-in operations** (BL-2479 to BL-2483), named per store (the store disambiguates, so the three account
  stores share names): `content`: `put_file`, `read_file`, `list_folder`, `delete_file`, `set_read_only`,
  `create_folder`; `mail`: `deliver`, `list_mailboxes`, `list_messages`, `read_message`; `bus`: `publish`, `enqueue`,
  `browse_queue`, `read_retained`, `read_log`; `accounts`, `proxy_accounts`, `tls_srp_accounts`: `add_account`,
  `set_password`, `remove_account`, `list_accounts`; `keyspace`: `set_key`, `read_key`, `list_keys`;
  `directory`: `add_entries`, `read_ldif`; `zones`: `add_zone`, `read_zone`, `list_zones`. `exchanges`, `producers`,
  `sessions` and `uploads` describe none (no host seeds them, FR-061). The typed members, routes, tools and facades
  stay and forward.
- **Control endpoint** (BL-2485), under the same bearer token, with two routes that clash with none in `/v1/`:
  `GET /v1/stores` answers `200` `{"stores":[{"store":"mail","operations":[{"name":"deliver","kind":"seed","description":"...","arguments":[{"name":"recipient","type":"text","required":true,"description":"..."}]}]}]}`
  (`kind` is `seed`, `read` or `list`; `type` is `text`, `integer`, `flag` or `bytes`);
  `POST /v1/stores/{store}/operations/{operation}` with an optional body `{"arguments":{...}}` answers `200`
  `{"store":"mail","operation":"deliver","kind":"seed","result":{...}}`. Refusals use the existing error body:
  `404 not_found` for an unknown store or operation, `400 bad_request` for a bad argument or a body that is not that
  JSON, `409 conflict` for a store's own refusal. A `{store}` that is not a valid name is `404 not_found`.
- **`Surl.Api`** (BL-2486): `IReadOnlyList<SurlStoreDescription> DescribeStores()` and
  `Task<SurlStoreResult> RunStoreOperationAsync(StoreName store, string operation, IReadOnlyDictionary<string, StoreArgumentValue>? arguments = null, CancellationToken cancellationToken = default)`;
  `SurlStoreResult.Json` is a `JsonElement`. An unknown store or operation throws `SurlNotFoundException`, a bad
  argument `ArgumentException` (the `StoreArgumentException`'s message), and a store's own refusal the new public
  `SurlStoreOperationRefusedException : InvalidOperationException` (`Store`, `Operation`, `Refusal`). The typed
  facades keep throwing `SurlSeedRefusedException`, which the generic member never does.
- **`surl-mcp`** (BL-2487): tools `list_store_operations` (`server_id`; the text is the JSON of `GET /v1/stores`)
  and `run_store_operation` (`server_id`, `store`, `operation`, optional `arguments` object; the text is the JSON of
  the control route's `200` body). A refusal is `isError: true` with the exception's message; the input schema says
  `arguments` is an object. `surl-mcp` serves the built-in stores' operations only. *Superseded by the BL-2518 amendment: any store the server holds is named.*
- **The seed option** (BL-2488, BL-2489): **`--seed <store>:<operation>[;<argument>=<value>]...`**, repeatable, also
  a `-K` line. It follows ADR-0101 decision 3: head `<store>:<operation>` split at its first `:`, attributes split at
  `;`, each at its first `=`, a bare key a `true` flag, percent-encoding for `%`, `;` and `=` in a key, unknown or
  repeated keys refused only at start (the keys are the operation's, known then). `OptionArgumentType` is
  `<store>:<operation>[;<argument>=<value>]...` (named by that shape); help category `testing` only; not in the
  short `--help` list (`IsInShortList: false`); it widens nothing the operator could not already seed, so no
  warning; secret: no. `Surl.Api`'s `AdditionalArguments` may carry it (it is the same reader). Items are applied
  in the order given, after the stores load and before any listener binds, through `RunOperationAsync` with the
  fault plan never consulted; only `Seed` operations are accepted (`the operation 'read_file' of the store
  'content' is a read, not a seed`). `keepOnReset` is not an option of its own: an operation that has it names an
  argument `keep_on_reset` (the keyspace, directory and zone operations do, ADR-0158), and a whole-instance reset
  returns each store to its configured state, so a `--seed` without `keep_on_reset` is gone after a reset, as every
  seed is.
  - *Refused at parse*, exit **2** (`SurlExitCode.FailedInit`), stderr `surl: option --seed: <reason>` and the
    usual `try 'surl --help'` line: `the item must start with <store>:<operation>` (no head or no `:`),
    `'Mail' is not a store name (lower-case letters, digits and single underscores, starting with a letter)`,
    `the operation name is missing`, and a broken attribute with ADR-0101's own texts (`an empty argument name`, a
    flag given a value is not checked here, a bad percent-escape). Whether the store and operation exist is only
    known at start.
  - *Refused at start*, exit **2** (`FailedInit`, no new `SurlExitCode` member, so no new exit-code row),
    nothing bound: `surl: --seed <store>:<operation>: <reason>` where `<reason>` is the exception's message above
    (`no store named 'keyspace' is held by this instance` for a store the instance does not hold, ADR-0158
    Amendment 1; `unknown argument 'x'`; or the store's own refusal, such as an unknown mail recipient).

### 6. `StoreChangeName`, the open counterpart of `StoreChange`

- **`StoreChangeName`** is a public readonly struct in `Surl.Protocol.Abstractions` shaped exactly as `StoreName`
  (decision 1): the same snake_case rule and 32-character maximum, the same exceptions, ordinal equality,
  `Text`, `IsWellKnown`, `TryGetStoreChange(out StoreChange)`, an implicit conversion from `StoreChange`,
  `WellKnown`, and a static property for each of the 19 members (`Written`, `Deleted`, `Delivered`, `Published`,
  `Enqueued`, `Acknowledged`, `AccountAdded`, `AccountRemoved`, `Seeded`, `Reset`, `Restored`, `Renamed`, `Created`,
  `MetadataStored`, `Committed`, `Bound`, `Unbound`, `MadeReadOnly`, `MadeWritable`) whose text is the snake_case
  of the member, as every host writes it today (`account_added`, `metadata_stored`, `made_read_only`). `StoreChange`
  stays, frozen at 19 members; a custom store publishes `new StoreChangeName("event_moved")`.
- **`StoreChangedEvent`** becomes `(StoreName Store, ..., StoreChangeName Change, ...)`. Publishers keep compiling
  through the two implicit conversions. `PreviousName` keeps its meaning (set for `renamed`), and `Account` still
  returns `Name` when the store is `accounts` and `null` otherwise.
- **The event JSON stays byte-identical** for every built-in store and change. `ISurlEventMemberWriter` gains
  `void Name(string name, string value)`: "a snake_case name of an open set, written as the string it is", which the
  writers (`RecordedEventWriter` in `Surl.Mcp`, `ControlEventMemberWriter` in `Surl.Control` and any test double) implement
  exactly as they write `Choice` of the same text. `StoreChangedEvent.WriteMembers` writes `store` and `change` with
  it. `Choice` stays for the closed enums.
- **Filters.** `SurlEventQuery` gains `Change` (`StoreChangeName?`) beside `Store` and the new `StoreName`, and
  filters events and exchanges (an exchange matches when one of its store changes matches) by any store name and
  change name; unset keeps today's behaviour. **The control endpoint** gains the `change` query filter on `GET /v1/events`
  and `GET /v1/events/wait` and **`surl-mcp`'s event tools gain a `change` argument**, each accepting any valid
  change name (an invalid one is `400 bad_request` / `isError`, the text `change must be a lower-case name of
  letters, digits and single underscores`); an unknown but valid name matches nothing. They are filed as BL-2496
  (control) and BL-2497 (`surl-mcp`) and are not part of BL-2492. The control endpoint's `store` filter and `stores`
  key accept the well-known names and the names of the stores the instance holds (BL-2463), their refusal text
  unchanged for an instance holding only built-in stores.

### 7. What stays the same

A well-known store name, an event's JSON, every existing route, tool, option and `--aihelp` text, every refusal text,
every exit code and both orders (decision 3) stay as they are unless a named decision above says otherwise: the
additions are `--seed`, two control routes, two tools, the `change` filters, the writer member `Name` and the public
`Surl.Api` members of decision 1 and decision 5. No NuGet package is added and no threshold changes. The decision
rests on the code and earlier ADRs; no upstream curl or Curl port measurement is cited, because no byte a protocol
server sends changes.

## Work

| Decision | Built by | The ADR decides what the task body leaves open |
| --- | --- | --- |
| 1 `StoreName` | BL-2461 | Shape, rule (1 to 32 characters), exceptions (`ArgumentNullException`, `ArgumentException`), `TryCreate`, implicit conversion from `StoreKind`, static well-known properties, `WellKnown`. |
| 1 keyed registrations | BL-2462 | Keys `ComposedStores`' registrations, snapshots and refusals by `StoreName`; the `StoreKind` overloads it kept were a bridge only, and BL-2466 deleted them. |
| 1, 4 control names | BL-2463 | `IControlTarget` gains `IReadOnlyList<StoreName> StoreNames`: the stores the instance **holds**. |
| 1 `Surl.Api` | BL-2464 | (a): the `StoreKind` members stay and `StoreName` ones are added beside (`SurlSnapshot.StoreNames`, `SurlEventQuery.StoreName`, `SurlSeedRefusedException.StoreName`); no breaking change. The task's acceptance criteria are rewritten. |
| 1 `surl-mcp` | BL-2465 | None beyond the task. |
| 1, 6 event | BL-2466 | Carries a `StoreName` on `StoreChangedEvent.Store`, written with the new `ISurlEventMemberWriter.Name(string, string)`; and deletes the `StoreKind` bridge overloads of `ComposedStores`. |
| 2 contract | BL-2467 | `ISurlStore` without `Operations`; adds `StoreSnapshot`, `StoreLoadContext`, `StoreLoadException`, `StoreAgreement`, `IStoreFolder` with the members of decision 2; `Instance` has its default. |
| 3 derivation | BL-2468 | `StoreOrdering`; the full derived load and reset orders are pinned in the task; cycle and unknown-dependency texts. |
| 2, 3 built-ins | BL-2469 | Declarations are the table of decision 3. |
| 3 agreement | BL-2470 | The relationship is `StoreAgreement` on the mail registration. |
| 4 registry | BL-2471 | `StoreRegistry.GetStore<T>()` matches a store's `Instance`; `isHeld`. |
| 2 load | BL-2472 | `LoadAsync(StoreLoadContext, ...)`, `StoreLoadException`, the folder names. |
| 3, 4 load walk | BL-2473 | Exchanges load in a second pass, last. |
| 4 typed properties | BL-2474 | `ObjectMetadataIndex` and the non-store services stay typed. |
| 4 seam | BL-2475 | `AdditionalStore(StoreName, Func<ComposedProtocolServices, ISurlStore>)`, `StoreRegistrationException` and its texts. |
| 4 `Surl.Api` | BL-2476 | `SurlStoreRegistration`, the `ArgumentException` texts. |
| 5 descriptors | BL-2477 | All the types of decision 5; adds `Operations` to `ISurlStore` as a default member. |
| 5 run | BL-2478 | `DescribeStores`, `RunOperationAsync`, the three exceptions and their texts. |
| 5 built-ins | BL-2479 to BL-2483 | Operation names per store (decision 5); arguments are the typed member's parameters in snake_case; `keepOnReset` is `keep_on_reset`. |
| 4, 5 | BL-2484 | The static `ComposedStores.StoreOrder` is removed; `RegisteredStoreOrder` stays and returns the derived order. |
| 5 control | BL-2485 | The two routes, the JSON shapes and `404`/`400`/`409`. |
| 5 `Surl.Api` | BL-2486 | `DescribeStores`, `RunStoreOperationAsync`, `SurlStoreResult`, `SurlStoreOperationRefusedException`; `SurlSeedRefusedException` is not reused. |
| 5 `surl-mcp` | BL-2487 | Tool names `list_store_operations` and `run_store_operation`, `server_id`, results as the control JSON. |
| 5 option | BL-2488 | `--seed`, item grammar, `testing` category, not in the short list, parse refusals with exit 2. |
| 5 apply | BL-2489 | Applies only `Seed` operations; exit 2 at start; no `keepOnReset` option, `keep_on_reset` argument; `AdditionalArguments` may carry it. |
| 6 name | BL-2490 | Same shape and rule as `StoreName`. |
| 6 event | BL-2491 | `Name` writer member; `PreviousName` and `Account` unchanged. |
| 6 filters | BL-2492 | `SurlEventQuery.Change` and the new `StoreName`; control and `surl-mcp` filters are BL-2496 and BL-2497. |
| 6 control filter | BL-2496 | `change` on `GET /v1/events` and `/v1/events/wait`. |
| 6 MCP filter | BL-2497 | `change` on the event tools. |
| 5 help | BL-2493 | The option's topic is `testing`; the routes' topic is `control`; no new topic. |
| all | BL-2494, BL-2495 | None beyond the tasks. |

## Alternatives considered

- **Open `StoreKind` with an `Other(string)` member.** Rejected: an enum cannot hold a name, and every `switch`
  and `Enum.GetValues` in the hosts would keep a case for it.
- **A `string` key.** Rejected: nothing validates it, so a misspelt name would reach a route or a filter.
- **One dependency list for both orders.** Rejected: it would reorder today's reset (bus before mail) or today's
  load (mail before bus), and ADR-0124 and the code's first-malformed-file behaviour pin both.
- **Replacing ADR-0100's load order with its text.** Rejected: behaviour wins, and the change would alter which
  malformed file is reported first.
- **Removing the `StoreKind` members from `Surl.Api`.** Rejected: a source and binary break of a published package
  to gain nothing, since both forms can sit side by side.
- **Reflection or assembly scanning to find stores.** Rejected: native AOT (root `CLAUDE.md`) and ADR-0124
  decision 2 require explicit registration.
- **Letting a test replace a built-in store.** Rejected for the reason ADR-0124 gave: the four-store invariants.

## Consequences

- A new protocol family adds a shared store by one `ISurlStore` class and one `options.Stores.Add` (or one
  `AdditionalStore`), and gets reset, snapshot, restore, load, save, seed, read, list, the event stream, the control
  endpoint and `surl-mcp` without an edit to `ComposedStores`, a host or an order list.
- `ComposedStores` shrinks to a runner over the registry (BL-2484 aims at 400 lines) and each built-in store's
  logic lives in its registration class. *Outcome: `ComposedStores.cs` is 211 lines, and with its twelve partial
  files (one per store, the chosen-store, operation and save members) the class totals 1,028 lines, against 926
  in one file before; each per-store partial file is a short set of one-line forwards to the store's registration.*
- `StoreKind` and `StoreChange` stay forever as the names of what Surl ships; the published `Surly.Surl.Api` gains
  members only.
- The `LoadsAfter` chain among the built-ins exists to preserve today's load order; a later ADR may drop it if the
  first-reported malformed file is allowed to change.
- Costs: two orders to declare, a fourth argument type to learn (`Bytes` as base64 in JSON and UTF-8 on the command
  line), and a duplicated spelling (`Store` and `StoreName`) in `SurlEventQuery` until a major version.

## Amendment 2026-12-09 (BL-2515): the built-ins declare their reset order, and an absent optional built-in is skipped

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09.

1. **Dependencies, not LoadsAfter.** Reset, snapshot and restore order comes from `Dependencies` (decision 3), so each
   built-in registration declares as its `Dependencies` every built-in before it in the sequence content, mail, bus,
   accounts, proxy accounts, TLS-SRP accounts, keyspace, directory, exchanges, producers, sessions, zones, uploads
   (`BuiltInStoreOrder`, one list as data). The table in decision 3 now reads "every built-in before it" in the
   `Dependencies` column, and registering the built-ins in any other sequence derives the same order. The full prefix,
   not just the previous store, is declared so that an absent optional store in the middle loses no ordering.
2. **The chain never reaches the load walk.** Declared with `LoadsAfter` (content after directory, mail after bus,
   directory after mail) the chain would be a cycle, so it is declared only on the registrations of the registry
   `ComposedStores` is built from; the load walk's registry holds `LoadedServiceStore`s, which keep declaring none.
3. **An absent optional built-in is skipped.** The proxy accounts, TLS-SRP accounts, keyspace, directory, exchanges,
   producers, sessions, zones and uploads exist only when composed or served. A `Dependencies` or `LoadsAfter` entry
   naming one that the registry does not hold is satisfied, never refused; `StoreOrdering` still refuses a name that is
   not a built-in's and is not registered ("depends on 'nope', which no store registers").
4. **Chosen for criterion 3 of BL-2515: start, not refuse.** An additional store depending on `exchanges` with no AMQP
   0-9-1 server composed starts, and comes after every store the instance holds. Refusing would make a test's own store
   depend on which protocols a given instance serves, against "Composable"; skipping costs nothing, as there is no
   exchange store to order after. Pinned by `ComposeAsync_AnAdditionalStoreDependingOnAnOptionalBuiltInThisInstanceDoesNotHold_StartsAndFollowsTheRest`.

## Amendment 2026-12-09 (BL-2519): when stores are saved

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 2 says what `SaveAsync`
receives but names no point at which it runs.

1. **Save point: the stop.** When `ComposedServing.ServeAsync` ends (the host cancelled it and the listeners are closed), the
   composition calls `SaveAsync` on every held store, one at a time in `RegisteredStoreOrder`, over the folder the store
   loaded from: `<data directory>/.surl/<FolderName>`, or the store's name when `FolderName` is `null`, as the load does.
   A crash saves nothing; a store that must survive one saves as it changes, as the mail store and the bus do.
2. **Only with `--directory`.** Without it every store is in memory and nothing is saved.
3. **A failed save warns, never ends the stop.** An `IOException` or `UnauthorizedAccessException` from a store's save is
   written to the log as `surl: warning: Could not save the <name> store in <folder>: <reason>`, and the stores after it are
   still saved.
4. **Built-ins unchanged.** The built-in registrations' `SaveAsync` still does nothing (except the `sessions` store's MQTT 5 part since BL-2957, [ADR-0093](ADR-0093-how-the-mqtt-5-broker-answers-mqtt5-mqtt5s-and-mqtt5-ws.md) Amendment 2026-12-22): they save themselves through the
   file systems their loaders kept, so their on-disk behaviour is as before.

## Amendment 2026-12-09 (BL-2512): every store loads through its own `LoadAsync`

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 3 says the load order is
derived and decision 2 gives each store a `LoadAsync`, but the first walk (BL-2473) still called per-store loaders.

1. **The walk calls `LoadAsync` and names no store.** `StoreLoadWalk` loads each registered store, in the order
   `StoreOrdering.DeriveLoadOrder` derives, by calling its `LoadAsync` with a `StoreLoadContext` whose folder is
   `<data directory>/.surl/<FolderName>` (or the store's name when `FolderName` is `null`) and whose `StateRoot` is
   `.surl`. A store registered through `AdditionalStores` loads at start in its derived place with no edit to the walk. The
   walk remembers what it loaded, so the second walk after the servers are composed (decision 3) loads only what was
   registered since: the `exchanges` store.
2. **Refusals are as before.** A `StoreLoadException` ends the start with `(37)` and the text `Could not read <file>: <reason>`;
   an unknown `Dependencies` or `LoadsAfter` name or a cycle, and a mail route the mail store refuses, end it with `(2)`.
3. **Mail and the bus keep saving to `--directory`.** Each store's own load runs over the store's `IStoreFolder`. The mail
   and bus registrations load in place over the file system and path a durable folder wraps, so what they write after
   start reaches the data directory; a folder that is not durable reads nothing; any other `IStoreFolder` goes through an
   in-memory copy. The old `Load*Async` loaders for the bus, mail, LDAP directory, object metadata index and DNS zones, and
   the `Compose*` helpers they used, are gone.

## Amendment 2026-12-09 (BL-2514): a refused store registration is a typed signal

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 4 lists the refusals
and says `Surl.Api` maps each to `ArgumentException`; it names no way to tell them from another start refusal.

1. **`SurlStartFailure.IsStoreRegistrationRefusal`.** An init-only `bool`, set by the composition for a built-in or
   duplicate store name, a dependency no store registers, a cycle, or a store created under another name than its
   registration's. Every refusal text of decision 4 is unchanged.
2. **`Surl.Api` reads the flag, never the message.** `CustomProtocolServers.ThrowIfStoreRegistrationRefused` throws the
   `ArgumentException` (parameter `options`) when the flag is set. It does remove the `(2) ` prefix from the text it
   passes on, as the composition always writes it, but it compares no text to decide. A reworded refusal still reaches a
   test as `ArgumentException`.

## Amendment 2026-12-09 (BL-2516): an additional store may depend on any built-in the instance holds

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 3 lets a custom store
declare `Dependencies = [accounts]`, but the start checked an additional store's dependencies against the stores
registered for loading, and the accounts were not among them, so a `calendar` store depending on `accounts` was refused with
"depends on 'accounts', which no store registers".

1. **The accounts are in the load registry.** The start registers an entry for the `accounts` store beside the others
   (a `LoadedServiceStore` over the account book, declaring no dependencies), so an additional store may name `accounts`,
   and so may name `content`, `mail` and `bus`. The reset order still comes from the registry `ComposedStores` is built from,
   where the accounts store's own registration sits, so the custom store resets after the accounts.
2. **Unchanged.** A dependency on a name no store registers is still refused at exit 2 with the same text. An optional
   built-in the instance does not hold is skipped, as the BL-2515 amendment says.

## Amendment 2026-12-09 (BL-2518): `surl-mcp` names any held store

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 4 says a custom store "is
named by `stores` in ADR-0195's three hosts" and decision 5 that `surl-mcp` serves the built-in stores' operations only;
`surl-mcp`'s `store` filter and `stores` arguments were closed enums of the 13 built-in names.

1. **A string, not an enum.** The `store` argument of `get_events` and `wait_for_event` and the `stores` array of
   `reset_server`, `snapshot_server` and `restore_server` are strings of at least one character. Their descriptions list
   the built-in names and `calendar` as examples. The schemas carry no `pattern`: `Surl.McpServing`'s schema checker accepts
   none, so the tools enforce the rule of decision 1 themselves with `StoreName.TryCreate`.
2. **Refusals.** A name outside the rule is `isError: true` with the text the other invalid-name refusals use (the `change`
   filter's wording). A well-formed name the server does not hold is `isError: true` with
   `the server holds no store named '<name>'`: the event tools ask the new public `SurlServer.GetHeldStoreNames()`
   (every held store, in registered order, whether or not it has operations); reset, snapshot and restore use the server's
   own refusal, which names the store.
3. **`run_store_operation` was already open.** It takes any store name (BL-2487), so the statement in decision 5 that
   `surl-mcp` serves the built-in stores' operations only is superseded: any store a test registers is reachable through the
   stores' tools.

## Amendment 2026-12-09 (BL-2526): a host's store may not take a built-in's folder or leave `.surl`

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09. Decision 2 lets a store choose its
`FolderName`, and the start loads a store from, and saves it to, `<data directory>/.surl/<FolderName ?? name>`; nothing
checked it, so a store named or foldered `objects` wrote into the object metadata index, and a folder of `..` left `.surl`.

1. **A folder name follows the `StoreName` rule** (snake_case ASCII, a-z, 0-9, `_`, starting with a letter, 1 to 32 characters),
   which has no `.`, `..`, `/`, `\`, `:` or `-`. `StoreRegistry.Add` refuses one that does not, for `FolderName` or, when it is
   `null`, for the store's name: `The store 'calendar' has the folder name '..', which is not snake_case ASCII (a-z, 0-9, _),
   starting with a letter, 1 to 32 characters.`
2. **Reserved folders**, listed from the code in `StoreFolderNames`: `bus`, `mail`, `ldap`, `objects`, `dns`, `amqp0`, `lock`
   (the data directory lock's file), and each well-known store name (a built-in with no folder of its own loads from its
   name). `.surl/hidden-share-names` is outside the rule already. A reserved one is refused:
   `The store 'calendar' has the folder name 'objects', which a built-in store uses.`
3. **`served_content`** is reserved as a built-in name and refused with decision 4's text, `The store name 'served_content' is a
   built-in store's.` It is registered for the servers only and the registry stores are reset from does not hold it, so a store
   that declares it in `Dependencies` or `LoadsAfter` is refused as `The store 'calendar' depends on 'served_content', which no
   store registers.`; before, it passed the first check and threw an uncaught `StoreRegistrationException` from the second.
4. Each refusal is exit 2 before anything binds and sets `IsStoreRegistrationRefusal`. `ContentFileSystemStoreFolder.ForStore`
   also throws `ArgumentException` for a folder name with an empty, `.`, `..`, `\` or `:` segment.

## Amendment 2026-12-09 (BL-2527): load and save failures of a host's store, and when the load runs

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-09.

1. **A load that lets a file error out is `(37)`.** `StoreLoadWalk` turns an `IOException` or `UnauthorizedAccessException` from
   any store's `LoadAsync` into `(37) Could not read <store folder>: <reason>`; no file is known, so the folder's description
   stands in. `StoreLoadException` and `ServiceStateLoadException` keep their own text.
2. **Any exception from a save is a warning.** `ComposedStores.SaveAsync` catches every exception from a store's save, writes the
   existing `Could not save the <store> store in <folder>: <reason>` line and still saves the rest; the serve outcome is unchanged.
3. **The save at serve end runs when serving throws too** (`ComposedServing.ServeAsync`, a `finally`); the exception still propagates.
4. **One load walk, after the exchanges.** The start registers the additional stores (and refuses a bad registration as `(2)`),
   composes the servers, registers the AMQP 0-9-1 exchanges, and only then walks the registry once, so a store that depends on
   `exchanges` loads after them. Before, a first walk before the servers skipped the optional dependency. A load failure of an
   additional store is now reported after the servers are composed, still before anything binds.

## Amendment 2026-12-10 (BL-2529): a store that cannot be saved at stop makes the stop a failure

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10; the coordinator's decision, recorded here.

1. **Exit 23.** Amendment 2026-12-09 decision 2 made a failed save a log warning only, so `surl` exited 0 and `Surl.Api` and
   `surl-mcp` reported a clean stop. Now `ComposedStores.SaveAsync` returns one `(23) Could not write <store folder>: <reason>` line
   for each store that failed (the others still save), and `ComposedServing.ServeAsync` ends with `SurlExitCode.CouldNotWriteFile`
   and a `SurlStartFailure` of those lines, which `surl` writes after `surl: `. The `surl: warning: Could not save ...` log line
   is gone.
2. **Serving that already failed stands.** When serving ended with a non-`Ok` code (`(45)`, `(6)`, `(125)`), that outcome is
   returned unchanged and each save failure is written to the log as `surl: warning: (23) Could not write ...` instead.
3. **`Surl.Api`.** `SurlServer.StopAsync` returns `CouldNotWriteFile` (or `InternalError` when serving crashed), and the new
   `SurlServer.StopFailure` holds the lines, one per line, `null` when the stop was clean. It is a property, not an exception, so a
   test's `await using` never masks the test's own failure. `StopAsync` and `DisposeAsync` release the callbacks, the serving and the
   data-directory lock even when the recording's pump faulted; that fault is then rethrown.
4. **`surl-mcp`.** `stop_server` answers `isError` with `StopFailure` as its text; the server is stopped and forgotten either way.
   `RunningSurlServers.StopAsync` finishes the stop before forgetting the server; a request cancelled before it begins leaves the
   server listed and running.
5. **The control endpoint.** A control engine that fails while serving is written to the log as `surl: warning: the control
   endpoint failed: <line>`; it never replaces the main outcome. (A faulted event feed could not be reproduced and is unchanged.)
6. **Help.** The `CouldNotWriteFile` row of `surl --aihelp exit-codes` also names a store that cannot be saved at stop.

## Amendment 2026-12-10 (BL-2536): sessions and producers publish when one starts or ends

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10.

1. **Reuse `Created` and `Deleted`; add no name.** `StoreChange` is frozen at 19 members (decision 6) and `StoreChangeName` is
   open, but a new name would make every test learn two words for "a thing came to exist" and every host's filter list grow for
   nothing. `Created` (the doc of which said "a folder or mailbox was created") now also says a session, token or producer id came
   into being, and `Deleted` that a session ended. Reset and restore stay `Reset` and `Restored`, so a test tells "the client
   connected" from "the test cleared the store" by the change name.
2. **What publishes, on `sessions` unless stated.** The MQTT 5 broker: `Created` for a new session (named by the client identifier),
   `Deleted` for one that ends (a clean-start replacement, a close with no expiry interval, or its expiry on the clock; the expiry's
   event has no exchange id). A resumed session publishes nothing. The OCI registry: `Created` when `/token` issues a token, named by
   the account (empty for an anonymous token). The MCP server: `Created` when `initialize` opens an HTTP session and `Deleted` when
   a `DELETE` ends it, named by the login (empty when anonymous); `Created` when the authorization server issues an access token,
   named by its account. The Kafka broker, on `producers`: `Created` when InitProducerId assigns a producer id, named by the id
   in decimal. Each carries the exchange id of the request that made it.
3. **Never the secret.** An event carries no token or session id (ADR-0124 decision 5), so the name is the owner, never the token.
4. **Revocation.** Revoking every OCI or MCP token is reset or restore, published as `Reset` or `Restored` (BL-1232, BL-1233). An OCI
   token or an idle MCP session that lapses is dropped the next time it is looked up, so nothing publishes at that moment: no
   timer runs for it. The MQTT 5 session's expiry has a timer and does publish.
5. **Wiring.** `Mqtt5BrokerState.Events` (public, default discarding) is set by `Surl.Composition`; the other three publish through
   `ExchangeContext.Events`. The other `sessions` entries (SignalR, Socket.IO, CoAP, BL-2535) publish only reset and restore for now.