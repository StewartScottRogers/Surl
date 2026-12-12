# Surl.Composition.Stores.UnitLibrary

The shared stores' composition root: the store extension point and every shared store's composition, save, load, snapshot and restore (ADR-0206 decision 2). A composition root (ADR-0206 decision 4): no protocol server may reference it, and it references no host and neither Surl.Cli nor Surl.Composition.

Scaffolded empty by BL-2552 (ADR-0206, Project-Split-Plan task C1); the moves that fill it are
named in ADR-0206. It is held to the same quality gates as every library.

Holds since BL-2553 (C2), namespace `Surl.Composition.Stores`: `StoreRegistry`, `StoreDescription`, `StoreRegistrationException`,
`StoreOrdering`, `BuiltInStoreOrder`, `StoreFolderNames`, `SameNameStores`, `StoreLoadWalk`, `DelegateStoreAdapter`,
`AdditionalStore`, `LoadedServiceStore`, `ServiceState`, `ServiceStateLoadException`, `TakenSnapshot` and
`ContentFileSystemStoreFolder`. `AdditionalStore`'s factory takes `IAdditionalStoreServices`, which `Surl.Composition`'s
`ComposedProtocolServices` implements, so this library never names `ComposedProtocolServices`. `InternalsVisibleTo` is for
`Surl.Composition.Stores.UnitTests` and `Surl.Composition.UnitTests` only.

Holds since BL-2554 (C3), same namespace: the 22 `*StoreRegistration` classes, `CoreStoreRegistrations`, `DnsZoneFolderStore`,
`MailOwnerAgreement`, `IdentifierRandomNumberGenerator`, `AccountBookStoreOperations`, `AccountOperationArguments`, the `Composed*` page
and result types with `ComposedStoreException` (the registrations return them, so they moved ahead of C4), `StoreReadLimit` (the
16 MiB read limit that `ComposedStores.MaxReadBytes` re-exports) and `MailStoreSettings` (what `MailStoreRegistration.LoadAsync` takes
instead of the parsed command line; `SurlServerComposition` reads the command line, so this library never names `Surl.Cli`).
Registration types that the server start in `Surl.Composition` (`SurlServerComposition.Stores.cs` and `.UnderTheLock.cs`) calls are `public` with XML docs, and stay so: the start does not move here.
Holds since BL-2555 (C4), same namespace: `ComposedStores` and its 12 partials (a partial class cannot span assemblies, so `.Save` came
with it), `ComposedSnapshot` (the facade returns it), and `AccountGroupExpansion` with its `AccountGroupDefinition` and
`AccountGroupMember` input types. `AccountGroupExpansion` names no command-line type: `Surl.Composition`'s `CommandLineAccountGroups`
maps `ConfiguredGroup` and `ConfiguredMember` to them (ADR-0206 decision 8). `AccountStoreRegistration` and
`ProxyAccountStoreRegistration` are internal again.
Holds since BL-2556 (C5), same namespace: StoresSavedWhenDisposed (saves the stores when a serving is disposed; public because ComposedServing calls it) and the data directory lock, DataDirectoryProbe, DataDirectoryLock and DataDirectoryLockOutcome (public: surl, Surl.Api and the start take them as seams).
Narrowed to internal by BL-2557 (C6) because nothing outside this library calls them any more: `ContentFileSystemStoreFolder`, `MailOwnerAgreement`
(so the `MailStoreRegistration` constructor is internal too: `CoreStoreRegistrations` builds it) and `StoreReadLimit`. `DnsZoneFolderStore` stays public
(`SurlServerComposition` reads its `ZoneFolderName`), as does `TakenSnapshot` (`DelegateStoreAdapter`'s public constructor takes its delegate).

## Store notes

Moved here from `Surl.Composition`'s CLAUDE.md by BL-2557 (C6). They describe the stores and `ComposedStores`; the names
`SurlServerComposition`, `ComposeStores`, `ComposeUnderTheLockAsync`, `ComposedServing`, `ComposedProtocolServices` and `ComposedControlTarget` are in `Surl.Composition`,
which composes the start and calls this library. Tests named in these notes are in `Surl.Composition.UnitTests` (they start servers) unless they are
`StoreRegistryTests`, `StoreOrderingTests`, `StoresSavedWhenDisposedTests` or one of the `*StoreLoadTests` of the content store, directory, bus and zones,
which are in `Surl.Composition.Stores.UnitTests`; BL-2569 moves the ones that start no server.

- Saving (ADR-0200 Amendments 2026-12-09, BL-2519, BL-2527): when `ComposedServing.ServeAsync` ends, even by an exception, `ComposedStores.SaveAsync` calls each
  held store's `SaveAsync` over `<data directory>/.surl/<FolderName ?? name>`, only with `--directory`; any exception is one `(23) Could not write <store folder>: <reason>` line (BL-2529, ADR-0200 Amendment 2026-12-10) and the rest still save. `ServeAsync` then ends `CouldNotWriteFile` with those lines, unless serving already failed: that outcome stands and the lines go to the log as `surl: warning: ` ones. A control engine that failed while serving is logged as `surl: warning: the control endpoint failed: ...`, never the outcome. Built-ins' saves do nothing.
  Tests: `SurlServerCompositionTests.AdditionalStores.cs`.

- Store control per instance (ADR-0124 decision 3, BL-805): `ComposedServing.Stores` is a
  `ComposedStores` built from one `StoreRegistry` of the instance's stores (`ComposeStores`: the content store and object metadata
  index, mail store, message bus and account book among them; the account book is the policy's `Settings.Accounts`, which `AuthenticationComposition.ComposeSettings`'
  three-argument overload builds over the instance's stream, so account changes are published too).
  Seeds go through each store's own seed path: `SeedMailAsync` and `SeedPublishAsync`/`SeedEnqueueAsync`
  then save the store (a bus save that fails throws `IOException` with its message), `SeedFileAsync`,
  `DeleteFileAsync` (BL-954; Done or Absent, never the fault plan), `SeedFolder`, `AddAccount`, `RemoveAccount`.
  Whole-instance reset, snapshot and restore (`ResetAsync`, `TakeSnapshotAsync`, `RestoreAsync`) cover every store
  in `ComposedStores.RegisteredStoreOrder`, in that order (a restore: the stores the snapshot holds, in the order
  taken); `ResetAsync` and `TakeSnapshotAsync` also take one `StoreName`, and all three also take a set of them (BL-2462: registrations, `RegisteredStoreOrder`, `ComposedSnapshot.StoreNames`, `TakenSnapshot.Store` and `ComposedStoreException.Store` are `StoreName`s; `ComposedSnapshot.Stores` lists only the built-in ones as `StoreKind`s, and `ComposedStores` has no `StoreKind` overload; a refusal names a built-in store by its `StoreKind` member name, an additional one by its text)
  (ADR-0195, BL-2291; below). The built-in stores come first four always (content, mail, bus, accounts) and the others
  follow them, each only when composed or served, in the order `BuiltInStoreOrder` declares (BL-2515; derived from
  each one's `Dependencies`, never from registration order): proxy accounts, TLS-SRP accounts, Redis keyspace, LDAP directory, AMQP 0-9-1 exchanges, Kafka producers,
  sessions, DNS zones, uploads. The Redis keyspace, the LDAP directory and the DNS zones are held only when a
  listen URL serves them (`redis` or `rediss`, `ldap` or `ldaps`, `dns`; ADR-0158 Amendment 1). The
  first refusal stops a whole-instance operation with a `ComposedStoreException`
  (an `InvalidOperationException` whose `Store` names the store, the store's own refusal inner). A
  `ComposedSnapshot` holds one snapshot per store, `ByteCount` together, refused past
  `MaxSnapshotBytes` (`DefaultMaxSnapshotBytes`, 256 MiB) at the store that passed it; another
  instance's snapshot is an `ArgumentException`. With `--directory` the content store (its index is on
  disk), the mail store, the bus, the AMQP 0-9-1 exchanges and the uploads refuse reset, snapshot and restore, so
  a whole-instance reset or snapshot stops at `Content` (a `--share` on disk makes the content store and the
  uploads refuse too); seeding content, mail and the bus is allowed, and accounts stay controllable. Tests:
  `ComposedStoresTests`.
- A chosen set of stores (ADR-0195 decisions 2, 3, 4, 5 and 8, BL-2291; `ComposedStores.ChosenStores.cs`):
  `ResetAsync`, `TakeSnapshotAsync` and `RestoreAsync` over an `IReadOnlyCollection<StoreName>` change only the
  named stores, in `RegisteredStoreOrder` (a restore: the snapshot's order), a name given twice counting once.
  Before anything changes, a null set is an `ArgumentNullException`, an empty one an `ArgumentException`, a store
  not held `<Store>: This instance does not hold this store.` and, for a restore, one not in the snapshot
  `<Store>: The snapshot does not hold this store.` (each a `ComposedStoreException` naming the first, built-in stores in `StoreKind`
  declaration order, then additional ones by name). No store follows another, with one exception: a reset or restore of exactly one of `Mail` and
  `Accounts` (a set, a single `StoreName`, or a snapshot holding only one) is followed at once by
  `MailOwnerAgreement`, which for each name ever held (the configured names and every `AddAccount` name, but the
  empty one and the shared folders' owner's) calls `MailboxStore.AddOwner` when the book holds it and it is
  mail-eligible or configured, else `RetireOwner` when the book does not hold it or it was mail-eligible before;
  its failure names the `Mail` store. With both, or neither, nothing extra happens. `AddAccount` and
  `RemoveAccount` go through the same class, under the one lock the agreement holds, so neither is seen half done. The control endpoint calls the set members when its `stores` query key is given (`ComposedControlTarget`, BL-2287) and the whole-instance ones otherwise; `Surl.Api` calls the whole-instance members and the set
  ones (BL-2292); `surl-mcp` takes the set through `Surl.Api` when a tool's `stores` argument is given (BL-2293). Tests: `ComposedStoresChosenStoresTests`,
  `ComposedStoresMailAgreementTests`.
- The Redis keyspace (ADR-0158, BL-1161): the instance's one keyspace (made by `ComposedProtocolServices.RegisterKeyspace()` on first use over its `TimeProvider` and `Events`, registered in `Stores` and found with `GetStore<RedisKeyspace>()`), which the `redis`/`rediss` `RedisServer` is built over; when that server is composed and a `redis` or `rediss` listen URL is served (never with `SURL_EXTENSIONS=0`; ADR-0158 Amendment 1, BL-1410) `RedisKeyspaceStoreRegistration` registers the `keyspace` store (`StoreName.Keyspace`; `BuiltInStoreOrder` puts it after the accounts and before the directory), and `ComposedStores.SeedKeyAsync` seeds a string key. A reset drops it unless it was seeded through the overload with `keepOnReset: true` (BL-2030), and then writes it back, its expiry measured again from the reset. Tests: `RedisKeyspaceStoreTests`.
- The DNS zones (ADR-0158, BL-1165): when a `dns` server is composed and a `dns` listen URL is served (never with `SURL_EXTENSIONS=0`; BL-1410) `DnsZoneStoreRegistration` registers the `zones` store (`StoreName.Zones`; `BuiltInStoreOrder` puts it after the sessions and before the uploads), over the `DnsZoneSet` in `ServiceState.Stores`, which `LoadDnsZonesAsync` builds over the instance's events; `ComposedStores.SeedZoneAsync` seeds a zone. Zones loaded from `--directory` are an in-memory copy of files read once (decision 6): a reset returns to them plus every zone seeded with `keepOnReset: true` (BL-2030), drops every other, and writes no file. The LDAP directory likewise is held and registered only when an `ldap` or `ldaps` listen URL is served, and `ComposedStores.SeedEntriesAsync` seeds it: a reset returns to the entries loaded at start plus every seed made with `keepOnReset: true`, writing no file. A seed of an unserved store is an `InvalidOperationException` (BL-1410). The control endpoint seeds through the signatures without the flag, so a reset drops what it seeds. Tests: `DnsZoneStoreTests`, `LdapDirectoryStoreTests`, `ServedStoresTests`, `ComposedStoresTests`.

- Adding a store (ADR-0200, BL-2469 to BL-2484; the wiki's "Adding a store" walks a test through it). Every store
  `ComposedStores` holds is an `ISurlStore` in a `StoreRegistry`, and `ComposedStores`' constructor takes the
  registry and the snapshot limit: it has no per-store constructor parameter, and the order it resets, snapshots and restores in is
  `StoreOrdering.DeriveResetOrder` over the held stores. The `ComposedStores.<Store>.cs` partials (`.Mail`, `.Accounts`,
  `.Bus`, `.Content`, `.Directory`, `.Keyspace`, `.Zones`, `.ProxyAccounts`, `.TlsSrpAccounts`) are typed facades over the
  registrations (`SeedMailAsync`, `ListMailboxes`, `SeedKeyAsync` and the like), kept for the hosts' typed calls; reset,
  snapshot and restore never read them. So a new built-in store is one registration class plus one
  `registry.AddBuiltIn` line in `ComposeStores` (or `CoreStoreRegistrations`), with no partial and no other edit; a store of a host's own
  (`AdditionalStore`, described in `Surl.Composition`'s CLAUDE.md) is one `AdditionalStores` entry. Each built-in store has its own class:
  `ContentStoreRegistration`, `MailStoreRegistration`, `MessageBusStoreRegistration`, `AccountStoreRegistration`,
  `ProxyAccountStoreRegistration`, `TlsSrpAccountStoreRegistration`, `RedisKeyspaceStoreRegistration`,
  `LdapDirectoryStoreRegistration`, `Amqp0ExchangeStoreRegistration`, `KafkaBrokerStoreRegistration`, `DnsZoneStoreRegistration`
  and the uploads and sessions entries, which `SameNameStores.Combine` joins from `S3UploadStoreRegistration`,
  `AzureStagedUploadStoreRegistration`, `GcsStagedUploadStoreRegistration`, `OciUploadStoreRegistration` and
  `Mqtt5SessionStoreRegistration`, `OciTokenStoreRegistration`, `McpSessionStoreRegistration`. `DelegateStoreAdapter`
  is the adapter the small stores built from reset and snapshot delegates share (a `TakenSnapshot` delegate is adapted to the `StoreSnapshot`; its `FolderName`
  is `null`, and its `LoadAsync` and `SaveAsync` do nothing). `ContentFileSystemStoreFolder` is the `IStoreFolder` a store
  loads through: `<data directory>/.surl/<folder>` on the content file system, the `.surl` root read-only as its
  `StateRoot`, refusing a path that leaves the folder. Each built-in declares every built-in before it in `BuiltInStoreOrder` as its `Dependencies` (a dependency on an optional built-in the instance does not hold is skipped, so an additional store may depend on `exchanges` with no AMQP server); `LoadsAfter` is content
  after directory, mail after bus, directory after mail, zones after content, exchanges after zones; the mail
  registration declares `StoreAgreement(accounts, ...)`, which `ComposedStores` runs after a reset or restore that reached
  exactly one of the two. The reset registry is never load-ordered (its chain would cycle with `LoadsAfter`);
  `StoreLoadWalk` calls each store's own `LoadAsync` (BL-2512); and an
  additional store may depend on `accounts`, which every instance holds. Tests: `BuiltInStoreDeclarationsTests`,
  `StoreRegistryTests`, `StoreOrderingTests`, `ComposedStoresAgreementTests`.

- Reading the content store back (ADR-0164, BL-1197): `ComposedStores.ReadFileAsync` (bytes, size, modification time, content type) and `ListFolder` (name, kind, size, ordinal order, `afterName` cursor, limit 1 to 1000), results as `ComposedReadResult<T>`. A request path is mapped by `ContentStore.MapRequestPath` (a refusal such as `..` is `Refused`), `/.surl` and anything hidden is `NotFound`, a file over `MaxReadBytes` is `TooLarge`; nothing is published and no fault rule is asked. Tests: `ComposedStoresContentReadTests`.

- Reading the message bus back (ADR-0164, BL-1198): `ComposedStores.BrowseQueue` (ready messages in delivery order, `afterPosition` cursor, limit 1 to 1000, ready and in-flight counts), `ReadRetainedMessage` and `ReadLog` (records from an offset, `NextOffset`, `HighWatermark`, limit 1 to 1000). An unknown queue, a topic with no retained message and a topic with no log are `NotFound`; an offset outside the log or a bad limit is `Refused`. Nothing is consumed, acknowledged, published or fault-checked. Tests: `ComposedStoresBusReadTests`.

- Reading the Redis keyspace back (ADR-0164 decision 9, BL-1218): `ComposedStores.ReadKey` (database, key bytes; type, size, expiry and a string's value; over `MaxReadBytes` is `TooLarge`) and `ListKeys` (database, `KEYS` glob, `after` cursor, limit 1 to 1000), from `RedisKeyspace.ReadKey`/`ListKeys`, which remove no expired key and publish nothing. When no `redis` or `rediss` listen URL serves the keyspace (with `SURL_EXTENSIONS=0` nothing does), a key is `NotFound` and a listing an empty page. Tests: `ComposedStoresKeyReadTests`, `ComposedControlTargetKeyReadTests`.

- The S3 server's open multipart uploads (ADR-0167, BL-1229): when an `s3` server is composed (never with `SURL_EXTENSIONS=0`) `S3UploadStoreRegistration` registers the `uploads` store (`StoreName.Uploads`), which `BuiltInStoreOrder` puts last. Reset and restore abort every open upload through `S3ProtocolServer.AbortOpenUploadsAsync` (temporary files deleted, slots freed) and publish one `StoreChangedEvent` named `s3`; snapshot holds 0 bytes. A disk-backed content store (`ContentStore.IsControllable` false) refuses with `InvalidOperationException`. Tests: `S3UploadStoreTests`.

- The Azure Storage server's staged blocks (ADR-0167, BL-1230): `AzureStagedUploadStoreRegistration` is the S3 entry's twin. Reset and restore discard every staging (uncommitted blocks and their temporary files, Data Lake appends, remembered committed block lists) through `AzureStorageProtocolServer.DiscardStagedUploadsAsync` and publish one `StoreChangedEvent` named `azure`; snapshot holds 0 bytes; a disk-backed content store refuses. `SameNameStores.Combine` joins the S3 and Azure entries into the one `uploads` registration (events in order: `s3`, then `azure`), because `ComposedStores` finds a store by its `StoreName`. Every extended server is composed whichever listen URLs are given, so both entries exist whenever the extended servers are on. Tests: `AzureStagedUploadStoreTests`.

- The Google Cloud Storage server's open uploads (ADR-0167, BL-1231): `GcsStagedUploadStoreRegistration` is the S3 and Azure entries' twin. Reset and restore abort every open resumable and XML multipart upload through `GoogleCloudStorageProtocolServer.AbortOpenUploadsAsync` (temporary files deleted, slots freed) and publish one `StoreChangedEvent` named `gcs`; snapshot holds 0 bytes; a disk-backed content store refuses. `SameNameStores.Combine` joins it after `s3` and `azure`. Tests: `GcsStagedUploadStoreTests`.

- The OCI registry's open uploads and tokens (ADR-0167, BL-1232): `OciUploadStoreRegistration` is the S3 entry's twin: reset and restore abort every open blob upload session through `OciRegistryProtocolServer.AbortOpenUploadsAsync` and publish one `StoreChangedEvent` named `oci` on the `uploads` store (joined after `gcs`); snapshot holds 0 bytes; a disk-backed content store refuses. `OciTokenStoreRegistration` joins the `sessions` store (after the MQTT 5 sessions, through `SameNameStores.Combine`): reset and restore revoke every token (`RevokeTokens`) and publish one event named `oci`; snapshot holds 0 bytes; it never refuses, tokens being memory only. Tests: `OciStoreTests`.

- The MCP server's OAuth state and HTTP sessions (ADR-0167, BL-1233): `McpSessionStoreRegistration` joins the `sessions` store after the OCI tokens: reset and restore call `McpProtocolServer.ResetOAuthAndSessions` and publish one event named `mcp`; snapshot holds 0 bytes; it never refuses. Tests: `McpSessionStoreTests`.

- Live client sessions (ADR-0167, BL-2535): `ConnectionSessionStoreRegistration` joins the `sessions` store after the MCP entry, one entry each for SignalR (`SignalRHubRoutingProtocolServer.EndAllConnections`: every hub's `SignalRHubConnections.EndAll` forgets the negotiated, taken-up and suspended connections and ends each past its handshake with the farewell), Socket.IO (`SocketIoProtocolServer.EndAllSessions`: every attached session closed `1001`) and CoAP (`CoapObservations.StopObserversAndDiscardUploadsAsync`: every observation stopped, every flow's open Block1 upload discarded). Reset and restore end them and publish one event named `signalr`, `socketio` or `coap`; snapshot holds 0 bytes; none refuses. WebTransport has no entry: each session echoes only its own client's streams and datagrams, so none can deliver another test's traffic. Tests: `ConnectionSessionStoreTests`, and in each protocol's own tests `EndAllConnections`, `EndAllSessions` and `StopObserversAndDiscardUploadsAsync`.

- Session and producer lifecycle events (ADR-0200 Amendment 2026-12-10, BL-2536): beside reset and restore, the `sessions` store publishes `Created` and `Deleted` as they happen (never the token or session id; the name is the client id, account or login) and `producers` publishes `Created` per assigned Kafka producer id. The servers publish them themselves, through `ExchangeContext.Events`, except the MQTT 5 broker, whose `Mqtt5BrokerState.Events` this library sets in `ComposedProtocolServices.Mqtt5BrokerState`. Tests: `Mqtt5SessionStoreTests`, and each server's own tests.

- Reading the LDAP directory back (ADR-0164 decision 9, BL-1219): `ComposedStores.ReadDirectoryLdif` is `LdapProtocolServer.ExportDirectoryLdif` (`LdifWriter`: `version: 1`, each entry in order, `userPassword` omitted, over 16 MiB `TooLarge`, `NotFound` when no `ldap` or `ldaps` listen URL serves the directory). Nothing is published or fault-checked. Tests: `ComposedStoresDirectoryReadTests`.

- Reading the DNS zones back (ADR-0164 decision 9, BL-1220): `ComposedStores.ListZoneApexes` (each apex with its final dot, in the order added; an empty list when no `dns` listen URL serves the zones, as with `SURL_EXTENSIONS=0`) and `ReadZone(apex)` (`DnsZoneSet.ExportZone`: master-file text, a record a line with absolute names, a TTL and class `IN`, RDATA as `DnsZoneFileWriter` writes it; over 16 MiB `TooLarge`, `NotFound` for no such zone or when no `dns` listen URL serves the zones). Nothing is published or fault-checked. Tests: `ComposedStoresZoneReadTests`, `DnsZoneSetExportZoneTests`.

- Seeded mail and `DeliveredFor` (BL-1515): `ComposedStores.SeedMailAsync` goes through `MailboxStore.Seed`, so each `Seeded` event carries `DeliveredFor` holding the seeded recipient address (brackets removed). `ComposedStores.MailDeliveredToEnabled` reports whether `--mail-delivered-to` is on (the mail store's `DeliveredToEnabled`), so a host reads it instead of copying the option. Tests: `ComposedStoresMailOwnerTests`.
- The scripted HTTP answers (ADR-0201, BL-2539): `ComposedProtocolServices.RegisterScriptedResponses()` makes the instance's one `ScriptedHttpResponses` on first use (as `RegisterKeyspace` does), the `http`/`https` registration and the HTTP/3 server are given it, and `ScriptedResponseStoreRegistration` registers the `routes` store (`new StoreName("routes")`, no `StoreKind` member) when an `http` or `https` listen URL is served: `add_route` (seed), `list_routes`, `read_requests`, reset dropping the routes not kept and the recorded requests, snapshot and restore. `add_route` takes `interim` (BL-2827; `ScriptedInterimResponseText` reads the ADR-0201 amendment grammar into `HttpInterimResponse`s and writes it back for `list_routes`; a refusal names `interim`, never a value). Every host reaches it through the generic store operations (`--seed 'routes:add_route;method=POST;path=/orders;status=201'`). Tests: `ScriptedResponseStoreTests`.
- The XMPP rosters and offline messages (ADR-0204, BL-2541): `ComposedProtocolServices.RegisterXmppAccountBook()` makes the instance's one `XmppAccountBook` on first use (as `RegisterScriptedResponses` does), the `xmpp` registration is given it, and `XmppAccountStoreRegistration` registers the `xmpp` store (`new StoreName("xmpp")`, no `StoreKind` member) when an `xmpp` or `xmpps` listen URL is served: `add_roster_item` and `add_offline_message` (seed), `list_roster_items`, `list_offline_messages`, reset, snapshot and restore. Tests: `XmppAccountStoreTests`.
- The scripted TELNET conversation (ADR-0205, BL-2542): `ComposedProtocolServices.RegisterTelnetScript()` makes the instance's one `TelnetScript` on first use (as `RegisterXmppAccountBook` does), the `telnet` registration is given it, and `TelnetScriptStoreRegistration` registers the `telnet` store (`new StoreName("telnet")`, no `StoreKind` member) when a `telnet` listen URL is served: `set_banner`, `set_prompt` and `add_reply` (seed), `list_script` (list), `read_lines` (read), reset, snapshot and restore. Tests: `TelnetScriptStoreTests`.
- The OAuth 2.0 clients and issued tokens (ADR-0211 decision 6, BL-2628): OAuth2StoreRegistration registers the `oauth2` store (`new StoreName("oauth2")`, no `StoreKind` member) when the instance has an `OpenIdProvider` and serves `http` or `https`: `add_client`, `remove_client`, `issue_token` and `revoke_token` (seed kind), `list_clients` and `list_tokens` (never a secret or a token value; a token is listed by id). Changes are published as `Written`/`Deleted` named `client/<id>` and `client/<id>/token/<token id>`, taken from the books' `Changed` events. Reset keeps the clients given by the options (`OAuth2ClientBook.KeepAsStarted`), snapshot and restore carry SHA-256 hashes and each token's remaining lifetime. BL-2820 adds `list_codes` (id, client, subject, scope, state; never a code) and the authorization codes to reset, snapshot (SHA-256, remaining lifetime, used flag; a `plain` PKCE challenge is held as the S256 of the verifier) and restore, with events named `client/<id>/code/<code id>`. Device codes joined with BL-2635. Tests: `OAuth2StoreOperationsTests`, `OAuth2StoreCompositionTests`.
- BL-2843 adds `revoke_refresh_token` (seed; by id, refusing an unknown one, publishing `Deleted`) to the `oauth2` store when the provider has refresh tokens, and carries them in its snapshot and restore.
- The WebDAV dead properties and locks (ADR-0213 decision 6, BL-2786): `WebDavStoreRegistration` registers the `webdav` store (`new StoreName("webdav")`, no `StoreKind` member, `Dependencies` the content store) when the instance was given `--webdav` (`ComposeStores`; the state is `ComposedProtocolServices.RegisterWebDavState()`, one `WebDavState` per instance over the instance's clock and `IdentifiersForServer("webdav")`, so `--random-seed` repeats lock tokens). Operations: `set_property` (seed; `path`, `namespace`, `name`, `value`; published `Seeded`), `list_properties` and `list_locks` (list; the lock listing carries each token so `release_lock` can free a stuck lock), `release_lock` (seed, by token) and `clear` (seed, drops everything as deleting `/`). Changes come from `WebDavState.Changed` and are published as `Written`/`Deleted`/`Seeded` named by the decoded resource path, never with a token or a property value; reset and restore publish `Reset`/`Restored`. `WebDavContentFollower` subscribes to the event stream for the content store's `Deleted` and `Renamed` changes; nothing runs in the background, `Drain()` applies them (the store drains before each operation, reset and snapshot, and whatever reads the state for a request must drain first: BL-2857/BL-2858). A deleted or renamed-from path that exists again is left alone, so WebDAV's own `COPY`/`MOVE` and the follower do not undo each other. Tests: `WebDavStoreOperationsTests`, `Surl.Composition.UnitTests`' `WebDavStoreCompositionTests`.
- The resumable uploads (ADR-0221 decision 8, BL-2814): `ResumableUploadStoreRegistration.For(book, time, identifiers, events)` is the `uploads`-named store (`new StoreName("uploads")`) over the HTTP server's `ResumableUploads` book; it is composed when `ComposedProtocolServices.ResumableUploads` is set (BL-2863, joined to the built-in uploads store with `SameNameStores`). Operations: `seed_upload` (`path`, `length`, `bytes`, `base64`, `protocol` tus or draft, `metadata`; id from `IIdentifierRandom`; published `Seeded`), `list_uploads`, `read_upload` (first 1 MiB as base64), `cancel_upload`, `expire_uploads` and `clear`; an expired upload is dropped and published `expired` whenever an operation looks. Reset empties, snapshot keeps every upload with bytes, protocol, metadata and expiry. No event carries bytes. Tests: `ResumableUploadStoreRegistrationTests`, `Surl.Protocol.Http.UnitTests`' `ResumableUploadsBookTests`.

