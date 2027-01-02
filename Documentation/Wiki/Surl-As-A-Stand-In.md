# Surl as a stand-in for tests

A **stand-in** is a real Surl server that someone else's integration test runs against in place of
the real mail server, bucket, broker or file site - often several protocols at once (send over SMTP
and read over IMAP; upload over SFTP and check over HTTP; publish over MQTT and consume over NATS or
STOMP). The decision is [ADR-0124](../Planning/Decisions/ADR-0124-surl-is-a-stand-in-for-tests.md) and
root `CLAUDE.md`'s section "Surl is a stand-in for tests". Every example below is one a recipe test in
`Conformance/Surl.Conformance.UnitTests` runs, or is copied from the `Surl.Api` README, which its own
tests cover. Terms are in the [glossary](Glossary.md#stand-in-for-tests).

## The principles

- **Embeddable.** A test starts Surl inside itself through `Surl.Api` on port 0, in memory, with many
  instances side by side. No static mutable state.
- **Composable.** Any mix of protocols runs in one instance, and servers that do the same job share one
  store, so a cross-protocol scenario needs no glue.
- **Observable.** Each instance publishes every exchange and store change on one event stream; the
  exchange record, queries, waits, `Surl.Mcp`, the control endpoint and hooks all subscribe to it.
- **Controllable.** Stores are seeded before a test, reset between tests, snapshotted and restored.
- **Fault-injectable.** A server misbehaves on purpose - delay, drop, refuse a login, answer a chosen
  error, run out of space - per listener, account or path.
- **Deterministic.** Time comes from the injected `TimeProvider`; the non-secret identifiers are seedable.
- **Open for extension.** New protocols and new stores plug in by explicit registration, never a central switch ([Adding a store](#adding-a-store)).
- **Configuration as data.** One model serves the command line, `-K` files, `Surl.Api`, `Surl.Mcp` and the
  control endpoint, and it only grows.

All of it sits beside secure by default: anything that widens what a peer or a test may do is off until
asked for, and warned.

## Embedding with `Surl.Api`

```csharp
var options = new SurlServerOptions { ListenUrls = { "http://127.0.0.1:0" } };
options.Files["hello.txt"] = "hello"u8.ToArray();
await using var server = await SurlServer.StartAsync(options);
// server.BoundUrls lists every listen URL, in order, with its bound port.
```

Port 0 takes a free port, so tests never collide. Several servers run at once; each records only its own
exchanges and is changed only by its own faults. Recipe: `StandInParallelInstancesRecipeTests`
(`TwoServers_EachServesItsOwnFileAndRecordsOnlyItsOwnExchanges`,
`FaultAddedToOneServer_DoesNotAffectTheOther`). The full property list is in
[`Application/Surl.Api/README.md`](../../Application/Surl.Api/README.md); the overview is in the README's
[Using Surl from a test suite or an AI agent](../../README.md#using-surl-from-a-test-suite-or-an-ai-agent).

### Stopping quickly

Disposing a server waits up to 5 seconds for exchanges still open, and a connection a client keeps
alive is open even when no request is in progress, as is `HttpClient`'s pooled one. A test that is done
with its server sets `options.ShutdownGracePeriod = TimeSpan.Zero` (`surl --shutdown-grace 0`), which
cancels them at once ([ADR-0237](../Planning/Decisions/ADR-0237-the-shutdown-grace-period-is-an-option.md)).
Leave the default when the test must see a request that is still being answered finish.

## Composing protocols over the shared stores

One instance, one mail store, one content store, one message bus and one account store (ADR-0100), plus one
Redis keyspace, one LDAP directory and one set of DNS zones (ADR-0158). Mail
sent over SMTP is read over IMAP or POP3; a file uploaded over FTP or SFTP is fetched over HTTP, and a file uploaded over FTP is fetched over SMB too
(`UpstreamCurlSharesFilesFromFtpToSmbTests`); a message
published over MQTT reaches NATS and STOMP. The stores are configured by the layer-2 options (`--mail-domain`,
`--mailbox`, `--share`, `--bucket`, `--topic`, `--queue`, ...), which `SurlServerOptions` carries as
`MailDomains`, `Mailboxes`, `Shares`, `Buckets`, `Topics`, `Queues` and the like; see the README's
[Configuring a real server](../../README.md#configuring-a-real-server).

## Observing

Set `RecordExchanges` and read `server.Exchanges`: each `SurlExchangeRecord` has the listen URL that
accepted it, its scheme, the client's endpoint and the bytes both ways. Ask for what a test cares about
with a `SurlEventQuery` through `FindExchanges`, `FindEvents`, `WaitForExchangeAsync` and
`WaitForEventAsync`; a wait checks what is kept first and its timeout runs on `TimeProvider`, so a test
never sleeps or polls (ADR-0143):

```csharp
var delivered = await server.WaitForEventAsync(
    new SurlEventQuery { Scheme = "smtp", Kind = SurlEventKind.StoreChanged, Store = StoreKind.Mail, Account = "bob" },
    TimeSpan.FromSeconds(5));
```

`SurlEventQuery.Name` finds one store change by what it touched: the path, mailbox, topic, queue, key or
account, matched exactly or as a segment prefix (`/uploads` matches `/uploads` and `/uploads/report.csv`, not
`/uploads2`), case-sensitive, and only a `StoreChanged` event matches (ADR-0164 decision 8):

```csharp
var uploaded = await server.WaitForEventAsync(
    new SurlEventQuery { Store = StoreKind.Content, Name = "/uploads/report.csv" }, TimeSpan.FromSeconds(5));
```

## Controlling: seed, reset, snapshot, restore

```csharp
await server.Mail.DeliverAsync("alice@example.com", "Subject: hi\r\n\r\nhello\r\n"u8.ToArray());
await server.Files.PutAsync("/reports/a.txt", "contents"u8.ToArray());
await server.Messages.PublishAsync("sensors/1", "21.5"u8.ToArray(), retain: true);
server.Accounts.Add("bob", "builder");
var clean = await server.SnapshotAsync();
await server.RestoreAsync(clean);       // back to the snapshot
await server.ResetAsync();              // or back to how the server started
```

The Redis keyspace, the LDAP directory and the DNS zones are seeded the same way (ADR-0158):

```csharp
await server.Keys.SetAsync("seeded", "yes", TimeSpan.FromHours(1), database: 0);          // a string key, as SET would
await server.Directory.AddEntriesAsync("dn: dc=example,dc=com\nobjectClass: domain\ndc: example\n");   // LDIF content records
await server.Zones.AddZoneAsync("example.com", zoneFileText);                              // one zone, from zone-file text
```

A seed goes through the path a client would write by, so names, limits and events apply, and a seed never
trips a fault rule; one a client would be refused throws `SurlSeedRefusedException`, as does a seed of the
keyspace, the directory or the zones when no listen URL serves that store (`redis` or `rediss`, `ldap` or
`ldaps`, `dns`). A snapshot is an in-memory copy that only its own server restores; with `DataDirectory` set,
the stores on disk refuse reset, snapshot and restore with `InvalidOperationException` so a fixture never empties
a real directory, and a call that names only other stores succeeds ([Choosing the stores](#choosing-the-stores),
below). A key is at
most 16 MiB with its value, in database 0 to 15 and living 1 millisecond to 365 days; an LDIF seed and a zone
are at most 16 MiB each; the directory refuses a `changetype:` record and a value read from a file or URL, and
the zones refuse a second zone for an apex they hold. `ResetAsync` and `RestoreAsync` cover these three stores
as well as the first four, and also the broker state the message bus carries: the AMQP 0-9-1 broker's declared
exchanges and bindings and the MQTT 5 broker's sessions kept with no connection (ADR-0159).

Recipes: `StandInMailRoundTripRecipeTests.SeedMessage_ThenReadOverPop3_ReturnsTheSeededMessage` and
`ResetAsync_AfterSeeding_LeavesTheMailboxEmptyForTheNextTest`; for the directory,
`StandInLdapDirectoryRecipeTests` (`SeedEntry_ThenSearchOverLdap_PrintsTheSeededDnAndAttribute`,
`ResetAsync_AfterSeeding_TheSameSearchNoLongerFindsTheEntry`). Unit tests: `SurlServerTests.Lookups`.

### Choosing the stores

With no argument a reset, snapshot or restore acts on every store the instance holds. Each host also takes a
set of one or more stores, so a test resets the one thing it dirtied (ADR-0195). Only the named stores change.

| Host | How it names stores |
| --- | --- |
| `Surl.Api` | `ResetAsync`, `SnapshotAsync` and `RestoreAsync` overloads taking an `IReadOnlyCollection<StoreKind>` or an `IReadOnlyCollection<StoreName>` (which also names a store of your own); `SurlSnapshot.StoreNames` lists what a snapshot holds, `SurlSnapshot.Stores` the built-in ones |
| `surl-mcp` | the optional `stores` array on `reset_server`, `snapshot_server` and `restore_server` |
| control endpoint | the optional `stores` query key, names separated by commas: `POST /v1/reset?stores=accounts,sessions` (also on `POST /v1/snapshots` and `POST /v1/snapshots/<id>/restore`) |

```csharp
await server.ResetAsync([StoreKind.Accounts, StoreKind.Sessions]);   // nothing else changes
var mailOnly = await server.SnapshotAsync([StoreKind.Mail]);
await server.RestoreAsync(mailOnly, [StoreKind.Mail]);
```

The built-in names are `content`, `mail`, `bus`, `accounts`, `keyspace`, `directory`,
`zones`, `exchanges`, `sessions`, `producers`, `uploads`, `proxy_accounts` and `tls_srp_accounts`. Every other
store the instance holds is named the same way, such as `routes`, `sse` and `compression_dictionaries` on an HTTP
instance, `webdav` with `--webdav`, or a store of your own. A name given
twice counts once, and the order named does not matter. An empty set, an unknown name or the key given twice is
refused (`400 bad_request` on the endpoint). A store the instance does not hold, or on a restore one the snapshot
does not hold, is refused before anything changes (`409 conflict` on the endpoint, `isError: true` on `surl-mcp`).

**Which stores refuse on disk.** A named store on disk refuses, as a whole-instance call does, and nothing is
skipped silently:

| Stores | With `--directory` / `DataDirectory` | With a share on disk only |
| --- | --- | --- |
| `content`, `uploads` | refuse | refuse |
| `mail`, `bus`, `exchanges` | refuse | work |
| `accounts`, `proxy_accounts`, `tls_srp_accounts`, `keyspace`, `directory`, `zones`, `producers`, `sessions` | work | work |

So a server with a data directory can still reset, snapshot and restore everything it holds in memory, by naming
those stores. A whole-instance call there still changes nothing, because the content store is first and refuses.

**Mail follows the accounts.** When a call resets or restores exactly one of `mail` and `accounts`, the mail
store's owners are then made to agree with the account book: an account that is gone has no mail view (its mail is
kept), one that is back reaches its mail again, and an account added while serving keeps an `INBOX`. Naming both
or neither adds nothing. One limit: an account added while serving that may log in on no mail scheme, removed and
brought back by an accounts restore alone, keeps an empty mail view until the mail store is reset or restored too.

**Related stores are named together.** No store brings another with it: `content` alone leaves upload sessions
open, and `bus` alone leaves AMQP 0-9-1 bindings, MQTT 5 sessions and Kafka producer state as they were, so a test
that wants the group names the group. `sessions` is one store (MQTT 5 sessions, OCI tokens, MCP OAuth state and HTTP
sessions); naming it revokes every token.

Recipe: `StandInAccountResetRecipeTests.ResetAsyncOfAccountsOnly_AfterAddingAnAccount_RefusesTheAddedAccountAndServesTheConfiguredOne`,
upstream curl against a `--directory` server. Unit tests: `ComposedStoresChosenStoresTests`,
`ComposedStoresMailAgreementTests`, `StoreSetToolsTests` and `ControlStoreRequestsTests`.

### Start-time seeds

The keyspace, the directory and the zones also take seeds at start, which are what a reset returns to
(ADR-0158 decisions 3 and 4): `SurlServerOptions.RedisKeys`, `DirectoryLdif` and `DnsZones` in `Surl.Api`, and
`start_server`'s `redis_keys`, `directory_ldif` and `dns_zones` in `Surl.Mcp`.

```csharp
var options = new SurlServerOptions
{
    ListenUrls = { "ldap://127.0.0.1:0" },
    AllowAnonymous = true,
    DirectoryLdif = "dn: dc=example,dc=com\nobjectClass: domain\ndc: example\n",
};
await using var server = await SurlServer.StartAsync(options);
// ... the test may add more with server.Directory.AddEntriesAsync ...
await server.ResetAsync();   // the start-time entry stays; what was added while serving is gone
```

On both hosts they are applied before any listener binds. A reset (`ResetAsync`, `reset_server`) drops every
seed made while serving, brings back a start-time key changed or removed since, and measures each expiry again
from the reset. A refused one, including one for a store no listen URL serves, starts nothing: `Surl.Api`
throws `SurlSeedRefusedException` from `StartAsync`, and `start_server` answers `isError: true`. The shapes
and every refusal are in the [`Surl.Api`](../../Application/Surl.Api/README.md#start-time-seeds) and
[`surl-mcp`](../../Application/Surl.Mcp/README.md#start-time-seeds) READMEs. The command line takes `--seed` ([Adding a store](#adding-a-store)); the control
endpoint has no start-time seeds; `--directory` loads the directory and the zones.

Recipe: `StandInLdapDirectoryRecipeTests.ResetAsync_AfterStartTimeAndRuntimeSeeds_SearchStillFindsOnlyTheStartTimeEntry`.
Unit tests: `SurlServerTests.StartTimeSeeds` in `Surl.Api.UnitTests` and `StartServerSeedTests` in
`Surl.Mcp.UnitTests`.

## Reading back what a client left

A test checks the mail store, the content store and the message bus without opening its own IMAP, HTTP or AMQP
client (ADR-0164):

```csharp
var mail = await server.Mail.ListMessagesAsync("bob", "INBOX");                 // UID, size, flags, internal date
var message = await server.Mail.ReadMessageAsync("bob", "INBOX", mail.Messages[0].Uid);   // Summary and Bytes
var file = await server.Files.ReadAsync("/reports/a.csv");                      // Bytes, ByteCount, ModifiedAt, ContentType
var folder = await server.Files.ListAsync("/reports");                          // Entries (Name, IsFolder, ByteCount)
var queued = await server.Messages.BrowseQueueAsync("orders");                  // ready messages, never consumed
var retained = await server.Messages.ReadRetainedAsync("sensors/1");            // null when none
var log = await server.Messages.ReadLogAsync("events", fromOffset: 0);          // records and NextOffset
var key = await server.Keys.GetAsync("session:1");                              // Info (type, size, expiry) and Text
var keys = await server.Keys.ListAsync("session:*");                            // names, types and sizes, no values
var ldif = await server.Directory.ExportLdifAsync();                                // the LDAP directory as LDIF, no userPassword
var zone = await server.Zones.ReadAsync("example.com");                                 // one DNS zone as master-file text (Zones.ListAsync lists the apexes)
```

`ListMailboxesAsync(owner)` lists an owner's mailboxes. A read changes nothing, publishes no event, never
trips a fault rule and works on a `DataDirectory` server. One item is at most 16 MiB and a list takes `limit`
1 to 1000 (default 100), answering `HasMore`; a breach throws `SurlReadRefusedException`, an absent item
`SurlNotFoundException`. The `.surl` state folder is never served. The same reads are `Surl.Mcp` tools and
control-endpoint routes, below.

## Faults

A `SurlFault` is one `--fault` item: `Delay`, `DropConnection`, `RefuseLogin`, `ProtocolError`, `OutOfSpace`,
narrowed by `Listener`, `Scheme`, `Account`, `Path`, `Command`, `Stage`, `AfterBytes` and `Times`. A `drop` with `after-bytes` takes `close=reset` (the default, an abort) or
`close=graceful` (a clean close after the N-th byte, so a client sees a short body, not a reset), as in
`--fault "drop;after-bytes=4000000;close=graceful"`; `close` needs `after-bytes` above 0. With
`Stage = FaultStage.Command`, `AfterBytes` instead cuts one HTTP or HTTPS response after that many bytes of its body
(`--fault "drop;stage=command;path=/orders;after-bytes=300;times=1"`) and leaves every other response whole; only
those two servers cut, and every other scheme refuses the rule. Over HTTP/3,
DNS over QUIC and WebTransport, `graceful` closes the QUIC connection with `CONNECTION_CLOSE` `NO_ERROR`
(upstream curl 8.21.0 exits 56 at once over HTTP/3) and `reset` only stops answering (over HTTP/3 curl waits
for its own timeout; ADR-0188 amendments 5 and 6). Every other datagram protocol, plain UDP DNS included, only stops
answering. Give them at start in `Faults`, or at run time with `server.Faults.Add`, `Remove`, `Clear` and `List`. `surl --aihelp`
documents the `--fault` grammar; `Surl.Mcp` has `add_fault`, `list_faults` and `remove_fault`, and the
control endpoint has `POST /v1/faults`. Recipe: `StandInFaultRecipeTests`
(`RefuseLogin_ForAlice_MakesCurlFailWith401AndExit22`,
`ProtocolError_OnSmtpRcptTo_MakesCurlFailWithTheChosenReply`,
`DropConnection_Once_FailsTheFirstCurlAndLetsTheRetrySucceed`). Upstream curl 8.21.0 exits 56, 55 or 7 on a
connection `DropConnection` resets before any byte, by which side sees the reset first (7 when it arrives before
curl's own connect check finishes), so a test of a dropped connection accepts all three.

## Hooks and their bounds

`server.OnEvent(query, callback)` runs test code for each matching event; `server.Faults.AddOverride(scope,
decide)` computes a fault per request. Hooks are `Surl.Api` only. A callback never blocks a server (it has
its own bounded subscription and loses its oldest events if slow); an override is bounded by
`HookTimeLimit` (1 second by default); a hook that throws or times out is caught and published as a
`HookFailedEvent`; and a hook can choose only what a fault rule can, so it cannot loosen a secure default.
A throwing callback also writes a line to the log and is listed in `server.CallbackFailures`, so a test
can assert that list is empty.
Details in the `Surl.Api` README, "Hooks".

## Your own protocol server

`options.ProtocolServers.Add(new SurlProtocolServer("echo", services => new EchoServer(services.ContentStore)))`
registers a server for a new scheme, served beside the built-in ones through the same listeners, limits,
event stream and fault plan. Add only: a scheme Surl already serves is an `ArgumentException`. See the
`Surl.Api` README, "Your own protocol server".

## Adding a store

A protocol family that keeps its own state (a calendar, a ticket queue, a feature-flag table) joins the instance's
stores instead of hiding that state inside its server, so a test seeds, resets, snapshots, restores, reads and
observes it with the same calls it uses for mail and files (ADR-0200). The recipe is
`StandInCustomStoreRecipeTests` in `Application/Surl.Api.UnitTests`: one `SurlServer` runs SMTP and a test's own
`cal` line protocol over a test's own `calendar` store, and its tests seed, snapshot, reset and restore mail and the
calendar together. The client side is the test's own socket code, since no curl speaks `cal`.

**1. Implement `ISurlStore`** (`Surl.Protocol.Abstractions`). A store gives:

- `Name`, a `StoreName`: snake_case ASCII, 1 to 32 characters. The thirteen built-in names (`content`, `mail`, `bus`,
  `accounts`, `keyspace`, `directory`, `zones`, `exchanges`, `sessions`, `producers`, `uploads`, `proxy_accounts`,
  `tls_srp_accounts`) are taken.
- `ResetAsync` (back to the state it had at start) and `TakeSnapshotAsync` (the bytes held, and the restore that puts
  back what was taken). A store refuses with `InvalidOperationException`; the composition wraps that in an exception
  that names the store.
- `Dependencies`, `LoadsAfter` and `Agreements` (step 3), and `FolderName`, `LoadAsync` and `SaveAsync` (step 7).
- Optionally `Operations` (step 5) and `Instance`, the object `GetStore<T>()` matches against `T`, which is the store
  itself unless a registration wraps a domain object.

**2. Register it** on `Surl.Api` with `options.Stores.Add(new SurlStoreRegistration(name, services => store))`, beside
the `options.ProtocolServers.Add` of the protocol that reads it (these lines are the recipe's):

```csharp
options.Stores.Add(new SurlStoreRegistration(Calendar, services => new CalendarStore(Calendar, StoreName.Mail) { Events = services.Events }));
options.ProtocolServers.Add(new SurlProtocolServer("cal", services => new CalendarProtocolServer(services.GetStore<CalendarStore>())));
```

`Create` runs once per start, in the order the stores are listed, after the built-in stores are built and before any test
protocol server is created. The registry takes each store by an explicit call, with no scanning or reflection, so it is
safe under native AOT, and each instance owns its own registry, so many run side by side. Add only: a built-in name, a
name given twice, a store made under another name than it was registered under, or a dependency no store registers is an
`ArgumentException` from `StartAsync` (through `Surl.Composition` it is exit 2 with `(2) The store ...`).

**3. Declare what it depends on.** `Dependencies` names the stores that must come before this one in every order: load,
reset, snapshot and restore. The recipe's calendar depends on `mail`, so a reset visits mail first. `LoadsAfter` orders
loading only. `Agreements` are relationships a store declares with partner stores, which the composition runs once after
a reset or restore reached exactly one of the two (mail and accounts is the built-in one). The order is derived from the
declarations by a stable topological sort over registration order (`StoreOrdering`); a store that declares nothing
follows every built-in store, and a cycle ends the start with the same refusal.

- A store may depend on any built-in store, `accounts` included: the four every instance holds (content, mail, bus and
  accounts) are always registered, and a dependency on an optional built-in the instance does not hold (`exchanges`
  with no AMQP 0-9-1 server) is skipped, so the start goes ahead.
- The built-in stores' own order comes from the `Dependencies` each declares (ADR-0200, amendment 2026-12-09).

**4. Reach it from the protocol server.** `services.GetStore<T>()` (on `SurlProtocolServices`) finds the one store whose
`Instance` is a `T`: a test's own store, or the domain object of a built-in one. It throws `InvalidOperationException`
when no store is a `T` or several are, so ask for the most specific type. `services.Events` is the instance's event stream.

**5. Describe its operations as data.** `ISurlStore.Operations` lists `StoreOperation`s: a snake_case name, a kind
(`Seed`, `Read` or `List`), a description, its `StoreArgument`s (of type `Text`, `Integer`, `Flag` or `Bytes`, required
or not) and a `RunAsync` that writes its result through an `IStoreResultWriter` (`Text`, `Number`, `Flag`, `Bytes`,
`BeginList`, `BeginItem`, `EndItem`, `EndList`). A host serves any store's operations without knowing the store, and
arguments are checked before anything runs, so a refusal changes nothing. A `Seed` never consults the fault plan and
publishes `Seeded`; a `Read` or `List` publishes nothing. The calendar describes `add_event` (a seed) and `list_events`
(a list):

```csharp
await server.RunStoreOperationAsync(Calendar, "add_event", Title("standup"));
var listed = await server.RunStoreOperationAsync(Calendar, "list_events", null);   // listed.Json: {"events":[{"title":"standup"}]}
var described = server.DescribeStores();   // each store that has operations, and what each takes
```

The other hosts serve the same operations by generic routes and tools, so a store added later needs no new route or tool:

| Host | List what stores offer | Run one |
| --- | --- | --- |
| `Surl.Api` | `DescribeStores()` | `RunStoreOperationAsync(store, operation, arguments)` |
| control endpoint | `GET /v1/stores` | `POST /v1/stores/<store>/operations/<operation>` with `{"arguments":{...}}`: `404` for an unknown store or operation, `400` for a bad body or argument, `409` when the store refuses |
| `surl-mcp` | `list_store_operations` | `run_store_operation` |

**The seed option.** The built-in stores describe their operations the same way (the account book's `add_account`, for
example), so `--seed <store>:<operation>[;<argument>=<value>]...` (repeatable) runs a seed operation of a store the
instance holds, each in the order given, after every store is composed and before any listener binds. A refused seed (no
such store, operation or argument, not a seed, or the store refuses) starts nothing and exits 2; `surl --aihelp testing`
says more. The command line cannot register a store of its own, so a test with its own store seeds it with
`RunStoreOperationAsync` after `StartAsync`.

**6. Name its changes.** A store publishes `StoreChangedEvent(Name, new StoreChangeName("event_added"), name, byteCount,
exchangeId)` on `services.Events`, and the record, hooks, control endpoint and `surl-mcp` all see it. A change name is
snake_case like a store name; the twenty-one well-known ones (`seeded`, `written`, `deleted`, `reset`, ...) are the
`StoreChange` members and convert implicitly. To find them: `SurlEventQuery.StoreName` and `SurlEventQuery.Change`
(`FindEvents`, `WaitForEventAsync`), the `store`, `name` and `change` query keys of the control endpoint's
`GET /v1/events` and `GET /v1/events/wait`, and the `change` argument of `surl-mcp`'s `get_events` and `wait_for_event`.

**7. Persist it, or do not.** `FolderName` is `null` for a store that is never persisted (the calendar) or the name of a
folder under `.surl` in the data directory. At start the composition loads each store in the derived order through
`LoadAsync`, given a `StoreLoadContext`: the store's `IStoreFolder` (`<data directory>/.surl/<FolderName>`, or the store's
name when `FolderName` is `null`, with `--directory`; an in-memory folder without it) and the read-only `.surl` root. A
malformed file throws `StoreLoadException`, which ends the start with exit 37. A store loaded from a durable folder
refuses reset, snapshot and restore, as the built-in stores on disk do (`ISurlStore`'s remarks); that refusal is the
store's own and the composition adds none. With `--directory`, when serving stops the composition calls `SaveAsync` on every
store, over the same folder it loaded from, so a second start loads what the first saved (ADR-0200, Amendment 2026-12-09,
BL-2519). A save that fails with an I/O error is a log warning and the other stores are still saved.

**Naming stores in a reset, snapshot or restore.** The `StoreName` overloads of `ResetAsync`, `SnapshotAsync` and
`RestoreAsync` take any held store, as in the recipe's `server.SnapshotAsync([StoreName.Mail, Calendar])`, and
`SurlSnapshot.StoreNames` lists every store a snapshot holds. `StoreKind` stays frozen at its thirteen members, and
`StoreChange` has twenty-one, one for each well-known change name. A store of your own never gets a member of
either; `StoreName` converts from a `StoreKind` wherever a name is
wanted, and `Surl.Api` keeps its `StoreKind` overloads, `SurlSnapshot.Stores` and `SurlEventQuery.Store` beside the
`StoreName` ones for the published package. The control endpoint's `stores` query key takes any held store's name;
`surl-mcp`'s `stores` array and `store` filter take any valid store name, so a test reaches a
store of its own there as it does through `Surl.Api` or the control endpoint.

**Where the built-in stores sit.** Each is its own registration class in `Surl.Composition`: `ContentStoreRegistration`,
`MailStoreRegistration`, `MessageBusStoreRegistration`, `AccountStoreRegistration`, `ProxyAccountStoreRegistration`,
`TlsSrpAccountStoreRegistration`, `RedisKeyspaceStoreRegistration`, `LdapDirectoryStoreRegistration`,
`Amqp0ExchangeStoreRegistration`, `KafkaBrokerStoreRegistration`, `DnsZoneStoreRegistration`, and the registrations the
uploads and sessions entries combine. `ComposedStores` is built from the registry of them alone, so a new built-in store is
one registration class and one registry entry.

Recipe: `StandInCustomStoreRecipeTests`
(`RunStoreOperationAsync_AddEventThroughTheGenericMemberAndTheControlRoute_BothLandInTheCalendar`,
`ACalClientListing_AfterBothSeeds_ReadsBothEvents`, `FindEvents_ChangeEventAdded_FindsTheTwoEventsAndNothingOfMail`,
`SnapshotResetAndRestore_MailAndCalendarTogether_BringBothBack`, `TwoInstancesSideBySide_EachHasItsOwnCalendar`). Unit tests:
`StoreRegistryTests`, `StoreOrderingTests` and `SurlServerCompositionTests.AdditionalStores` in
`Surl.Composition.UnitTests`; `CommandLineStoreSeedsTests` and `SurlServerCompositionTests.Seeds` for `--seed`;
`SurlServerTests.CustomStores` in `Surl.Api.UnitTests`; `ControlStoreOperationRequestsTests` and `StoreOperationToolsTests`.

## Determinism

`SurlServerOptions.TimeProvider` is the one clock every exchange and every wait runs on
(`TimeProvider.System` by default), so a test with a fake clock controls timestamps and timeouts.
`RandomSeed` (`--random-seed`, 0 to `long.MaxValue`, also `random-seed = <n>` in a `-K` file) makes the
non-secret identifiers repeat. Keys, nonces, challenges, salts, session and connection tokens and
cookies are never seeded (ADR-0124 decision 6); without a seed nothing is.

## The control endpoint, for suites not written in .NET

Started from `surl` or from `Surl.Api` (`SurlServerOptions.ControlListenUrl`, `ControlTokenFile`;
`SurlServer.ControlUrl` is the bound URL), as in
`options.ControlListenUrl = "http://127.0.0.1:0"; options.ControlTokenFile = "control.token";` on a `SurlServerOptions`
(`SurlServerTests.Control`; the `Surl.Api` README, "Control endpoint from a .NET harness").
`surl --control http://127.0.0.1:0 --control-token-file control.token <listen URLs>` serves HTTP and JSON
under `/v1/` on loopback, guarded by the bearer token (the file's first line, 32 to 1024 visible ASCII
bytes); `--control` without a token file is refused, and a request without the token gets `401`. Routes:
`GET /v1/events`, `GET /v1/events/wait`, `GET /v1/exchanges`, `GET` and `POST /v1/faults`,
`DELETE /v1/faults/<id>`, `POST /v1/mail?to=<mailbox>`, `PUT` and `DELETE /v1/files/<path>`,
`PUT` and `DELETE /v1/read-only-files/<path>` (mark a stored file read-only, or writable again),
`PUT /v1/file-owners/<path>` (set an entry's owner and group, JSON `{"owner":<n>,"group":<n>}`),
`PUT` and `GET /v1/links/<path>` (make a peer link, JSON `{"target":"<path>"}`, or read its target; making
needs `--allow-peer-links`),
`POST /v1/messages`, `PUT /v1/keys/<database>/<key>` (`expire_ms` query), `POST /v1/directory` (LDIF body),
`PUT /v1/zones/<apex>` (zone-file body), `POST /v1/accounts`, `PUT` and `DELETE /v1/accounts/<name>`,
`PUT` and `DELETE /v1/bearer-token`, `POST /v1/proxy-accounts`, `PUT` and `DELETE /v1/proxy-accounts/<name>`,
`POST /v1/tls-srp-accounts`, `PUT` and `DELETE /v1/tls-srp-accounts/<name>`, `POST /v1/reset`,
`POST /v1/snapshots` and `POST /v1/snapshots/<id>/restore`, each taking the optional `stores` query key
([Choosing the stores](#choosing-the-stores)). An account `POST` takes JSON
`{"user", "password"}` and an account or bearer-token `PUT` takes `{"password"}`. `/v1/bearer-token`
addresses the account with the empty user name, whose password is a Bearer token (`"user": ""` on
`POST /v1/accounts` adds it), not the token that guards the control endpoint. The read-back routes are all `GET`:
`/v1/mail/<owner>`, `/v1/mail/<owner>/<mailbox>` (`after_uid`, `limit`), `/v1/mail/<owner>/<mailbox>/<uid>`,
`/v1/files/<path>` (the bytes), `/v1/files/<path>/` (a listing; `after_name`, `limit`),
`/v1/queues/<name>/messages` (`after_position`, `limit`), `/v1/topics/<name>/retained` and
`/v1/topics/<name>/log` (`from_offset`, `limit`), `/v1/keys/<key>` (`database`) and `/v1/keys` (`pattern`, `after_key`,
`limit`, `database`), `/v1/directory` (LDIF, no `userPassword`), `/v1/zones` (the apexes) and
`/v1/zones/<apex>` (one zone as master-file text). `GET /v1/events` and `GET /v1/events/wait` also take `store`, `name` and `change`; `GET /v1/stores` and `POST /v1/stores/<store>/operations/<operation>` list and run any store's operations ([Adding a store](#adding-a-store)).
With curl, as the recipe runs it:

```
curl -sS --fail-with-body -X POST -H "Authorization: Bearer $TOKEN" \
     -H "Content-Type: message/rfc822" --data-binary @seed.eml \
     "http://127.0.0.1:<control port>/v1/mail?to=ann@example.test"
curl -sS --fail-with-body -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: text/plain" \
     -d "refuse-login;account=ann@example.test" "http://127.0.0.1:<control port>/v1/faults"
curl -sS --fail-with-body -H "Authorization: Bearer $TOKEN" \
     "http://127.0.0.1:<control port>/v1/events/wait?kind=exchange_ended&scheme=imap&timeout_ms=10000"
```

Recipe: `StandInControlEndpointRecipeTests`. The endpoint has no hooks (decision 5 keeps them in `Surl.Api`).

## `Surl.Mcp`, for AI agents

`surl-mcp` offers `start_server`, `list_servers`, `stop_server`, `get_exchanges`, `get_events`,
`wait_for_event`, `seed_mail`, `put_file`, `delete_file`, `set_file_read_only`, `set_file_owner`, `create_link`, `read_link`, `publish_message`, `set_key`, `add_ldap_entries`,
`add_dns_zone`, `add_account`, `remove_account`, `set_account_password`, `add_proxy_account`,
`remove_proxy_account`, `set_proxy_account_password`, `add_tls_srp_account`, `remove_tls_srp_account`,
`set_tls_srp_account_password`, `list_mailboxes`, `list_messages`, `read_message`,
`read_file`, `list_files`, `browse_queue`, `read_retained_message`, `read_log`, `read_key`, `list_keys`, `read_directory`, `read_zone` (the read-back tools; `get_events`
and `wait_for_event` also take `store`, `name` and `change`), `list_store_operations`, `run_store_operation`, `reset_server`,
`snapshot_server`, `restore_server`, `add_fault`, `list_faults` and `remove_fault`, and the `surl://aihelp`
resources. See [`Application/Surl.Mcp/README.md`](../../Application/Surl.Mcp/README.md).

`start_server` seeds the Redis keyspace, the LDAP directory and the DNS zones before any listener binds with
`redis_keys`, `directory_ldif` and `dns_zones`; `set_key`, `add_ldap_entries` and `add_dns_zone` seed them while
the server runs; and `reset_server` returns to the start-time seeds, dropping the later ones
([Start-time seeds](#start-time-seeds), above). `reset_server`, `snapshot_server` and `restore_server` take an
optional `stores` array to act on only those stores ([Choosing the stores](#choosing-the-stores), above).

## Recipes

A log collector has a page of its own: [Surl as a stand-in for a log collector](Syslog-As-A-Stand-In.md), and so
does a memcached cache: [Surl as a stand-in for a cache](Memcached-As-A-Stand-In.md).

Each is an `Integration` test class in `Conformance/Surl.Conformance.UnitTests`; upstream curl plays the
code under test, and a test is inconclusive where no pinned build is installed.

- **Email round trip** - `StandInMailRoundTripRecipeTests.cs`: `SendOverSmtp_ThenReadOverImapAndPop3_ReturnsTheSameMessage`,
  `SeedMessage_ThenReadOverPop3_ReturnsTheSeededMessage`, `ResetAsync_AfterSeeding_LeavesTheMailboxEmptyForTheNextTest`.
- **File upload** - `StandInFileUploadRecipeTests.cs`: `UploadOverFtp_ThenFetchOverHttp_ReturnsTheUploadedBytes`,
  `UploadOverSftp_ThenFetchOverHttp_ReturnsTheUploadedBytes`.
- **Object store** - `StandInObjectStoreRecipeTests.cs`: `UploadOverS3_ThenFetchOverHttpFtpAndSftp_ReturnsTheUploadedBytes`,
  `UploadOverFtp_ThenFetchOverS3_ReturnsTheUploadedBytes`, `UploadOverS3WithAWrongSecretKey_IsSignatureDoesNotMatchAndStoresNothing`.
  A bucket is a top-level folder of the content store, so S3, FTP, SFTP and HTTP see the same files. Upstream curl has no `s3`
  scheme: it signs an ordinary `https` request with `--aws-sigv4`. Start the server (the key pair is made up):

  ```
  surl --self-signed --throwaway-hostkey --allow-uploads --allow-anonymous -u AKIDSURLEXAMPLE:made-up-secret s3://127.0.0.1:9000/ ftp://127.0.0.1:2121/ sftp://127.0.0.1:2222/ http://127.0.0.1:8080/
  ```

  In a folder holding a file `report.txt`, run these with upstream curl. The first makes the bucket `reports`; the next gets that
  file over S3; then an object put over S3 is read back over HTTP, FTP and SFTP:

  ```
  curl -sS --ftp-create-dirs -u AKIDSURLEXAMPLE:made-up-secret -T report.txt ftp://127.0.0.1:2121/reports/from-ftp.txt
  curl -sS -k --aws-sigv4 aws:amz:us-east-1:s3 -u AKIDSURLEXAMPLE:made-up-secret https://127.0.0.1:9000/reports/from-ftp.txt
  curl -sS -k --aws-sigv4 aws:amz:us-east-1:s3 -u AKIDSURLEXAMPLE:made-up-secret -T report.txt https://127.0.0.1:9000/reports/from-s3.txt
  curl -sS http://127.0.0.1:8080/reports/from-s3.txt
  curl -sS -u AKIDSURLEXAMPLE:made-up-secret ftp://127.0.0.1:2121/reports/from-s3.txt
  curl -sS -k -u AKIDSURLEXAMPLE:made-up-secret sftp://127.0.0.1:2222/reports/from-s3.txt
  ```

  A wrong secret key is answered `403` with `<Code>SignatureDoesNotMatch</Code>`, and nothing is stored (the second command is
  answered `404`):

  ```
  curl -sS -k -i --aws-sigv4 aws:amz:us-east-1:s3 -u AKIDSURLEXAMPLE:wrong-secret -T report.txt https://127.0.0.1:9000/reports/refused.txt
  curl -sS -i http://127.0.0.1:8080/reports/refused.txt
  ```

- **LDAP directory seeds** - `StandInLdapDirectoryRecipeTests.cs` (tests named above).
- **Injected faults** - `StandInFaultRecipeTests.cs` (tests named above).
- **Parallel instances** - `StandInParallelInstancesRecipeTests.cs` (tests named above).
- **Publish and consume** - `StandInPublishAndConsumeRecipeTests.cs`:
  `PublishOverMqtt_ThenConsumeOverNats_ReceivesTheExactPayload`, `PublishOverMqtt_ThenConsumeOverStomp_ReceivesTheExactPayload`,
  `PublishOverMqtt_ThenConsumeOverRedis_ReceivesTheExactPayload`.
  Upstream curl speaks none of NATS, STOMP or Redis, so a test-local `TcpClient` writes those protocols' frames.
- **Control endpoint** - `StandInControlEndpointRecipeTests.cs`: `SeedMail_ThenReadOverImap_ReturnsTheSeededMessage`,
  `RefuseLoginFault_ThenReadOverImap_FailsWithLoginDeniedUntilTheFaultIsRemoved`,
  `WaitForEvent_AfterTheImapExchange_ReturnsThatExchange`, `Reset_AfterSeeding_LeavesTheMailboxEmpty`,
  `ControlRequestWithoutTheToken_IsRefusedWith401`.
