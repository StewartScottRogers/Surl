# Surl.Api

The .NET programming interface that starts and stops Surl's protocol servers in-process for a
test suite (ADR-0098; its design is ADR-0099 decisions 3 to 8). It is a product named for
itself, so it carries no `.UnitLibrary` suffix (a naming exception like `Surl.Console`), and it
is held to the same four quality gates as every `*.UnitLibrary`; `Measure-CodeQuality.ps1`
measures it by name.

## What it is

- `SurlServer.StartAsync(SurlServerOptions, CancellationToken)` turns the options into `surl`'s
  own words (`SurlServerArguments.Compose`: each listen URL, then each property that differs
  from its default as the option it names, then `ConfigFiles` as `--config`, then `AdditionalArguments`), parses them with
  `Surl.Cli`'s `CommandLineParser` and starts them through `Surl.Composition`'s
  `SurlServerComposition.ComposeAsync` and `ComposedServing.ServeAsync`, the same start `surl`
  runs. So every default is `surl`'s and every refusal is `surl`'s: it throws
  `SurlServerStartException` with the `SurlExitCode` and the lines `surl` writes after `surl: `.
- `mcp+stdio:` (BL-1594) is refused with `SurlServerStartException`, `FailedInit`, before anything binds
  (`SurlServer.McpStdioRefusal`): it serves a `surl` process's own standard input and output, which no
  in-process host can reach (ADR-0162 decision 1); a test listens on `mcp://127.0.0.1:0/`.
- It returns once every listener has bound; `BoundUrls` lists each listen URL in order with
  its bound port, as the status line writes it. `StopAsync` and `DisposeAsync` stop serving and
  release the data directory's lock, the serving and the callbacks even when the recording's pump faulted (BL-2529).
  The stop disposes the serving before it ends the recording and the callbacks, so what disposing publishes (a WireGuard peer's `ended` `TunnelSessionEvent` for each confirmed session, BL-2915) is recorded and reaches hooks.
  `StopAsync` returns the exit code `surl` would have exited with (`InternalError` when serving crashed,
  `CouldNotWriteFile` when a store could not be saved under `--directory`), and `StopFailure` holds the `surl` lines
  saying why (null when clean); it never throws for them (ADR-0200 Amendment 2026-12-10).
- Content is a data directory (`DataDirectory`, `--directory`) or files supplied in memory
  (`Files`, written by `InMemoryFiles` into the `InMemoryContentFileSystem` handed to the
  composition as `ContentWithoutDataDirectory`).
- `Log` receives the start-up warnings, the status lines and the exchange log at `LogLevel`;
  null is silent. `--help`, `--aihelp`, `--manual`, `--version`, `--log-file`, `--trace` and
  `--trace-ascii` belong to a host and are `ArgumentException`s.
- Accounts (`SurlAccount`), `UserFile`, `AuthenticationMethods`, the loosenings, TLS files,
  host keys and limits are typed properties (BL-616), each composed as its option by
  `SurlServerArguments.Compose`; a null or default property adds no word, so the default is
  `surl`'s. Misuse `--user` could not spell (a null, a `:` in a user name) and a negative
  duration other than `Timeout.InfiniteTimeSpan` are `ArgumentException`s.
- `RecordExchanges` (ADR-0099 decision 7 as ADR-0124 decision 1 amends it, off by default and
  adding no word) makes an `ExchangeRecordSubscriber`: it subscribes to `ComposedServing.Events`
  with bytes, at the largest capacity, before serving starts, and a pump task applies every event
  in stream order, under its `Gate`, to an `ExchangeRecordBook`. `SurlServer.Exchanges` snapshots
  the book as `SurlExchangeRecord`s (exchange ID, `ListenUrl` and `Scheme` from the
  `ExchangeStartedEvent`, client, `StartedAt`, the `SurlExchangeChunk`s in order, `Received`,
  `Sent`, `IsTruncated`) once the pump has applied every event the stream had published when the
  read began; `DroppedExchangeCount` counts the oldest dropped past `MaxRecordedExchanges`; bytes
  past `MaxRecordedBytesPerExchange` (both directions together) are cut. When the subscription
  drops events, every exchange not yet ended is marked `IsTruncated`; bytes or an end for an
  exchange whose start was dropped are ignored. Stopping disposes the subscription and waits for
  the pump, so the record stays readable. With recording off both throw
  `InvalidOperationException`; a non-positive bound is an `ArgumentException`. The levelled or
  trace log keeps its own `IExchangeLogFactory`.
- The same subscriber feeds an `EventRecordBook` (every event but bytes, at most
  `MaxRecordedEvents`, `DroppedEventCount`), and each kept exchange carries `ExchangeFacts` (its
  start, accounts judged, event kinds, stores changed). `FindExchanges`, `FindEvents`,
  `WaitForExchangeAsync` and `WaitForEventAsync` take a `SurlEventQuery`, matched by
  `ExchangeFacts.Matches` and `SurlEventFacts.Matches` (ADR-0143). A wait checks the books first,
  then wakes on each applied event (a `TaskCompletionSource` swapped under `Gate`); its timeout is a
  `CancellationTokenSource` on the instance's `TimeProvider`, and it throws `TimeoutException`
  with `ExchangeRecordSubscriber.TimedOutMessage`. Tests drive waits with `ManualTimeProvider`. Once the pump has ended
  (the server stopped, or the pump faulted) it completes that signal, and a wait with no kept match throws
  `ObjectDisposedException` saying the server stopped recording (BL-3082).
- Fault rules (BL-808, ADR-0124 decision 4): `SurlServerOptions.Faults` holds `SurlFault`
  records, each composed by `SurlFault.ToItem` as one `--fault` item (only `;`, `,`, `=`, `%` and control characters percent-encoded, as the control endpoint writes them) after
  the limits. `SurlServer.Faults` is a `SurlServerFaults` over `ComposedServing.Faults`: `Add`
  parses the item beside a fixed listen URL with `CommandLineParser`, so a refusal is the
  `ArgumentException` carrying `surl`'s text, then adds `FaultPlanComposition.ToRule`'s rule and
  returns its ID; `Remove` and `Clear` go straight to the plan. A runtime rule logs nothing.
  `List` (BL-963, ADR-0124 decision 8's `list_faults`) snapshots `FaultPlan.Rules` as
  `SurlFaultRule`s: `Id`, `Item` (`SurlFault.WithoutCountFrom(rule).ToItem()`, every key but
  `times`, so a spent rule still spells an item `surl` takes) and `Remaining` (the rule's `Times`,
  what is left of its count, `null` for always). Overrides are not listed.
  Tests bring clients in after start with `FakeListenerFactory.Accept`.
- Store control (BL-810, ADR-0124 decision 3): `SurlServer.Mail`, `Files`, `Messages` and
  `Accounts` (`SurlServerMail`, `SurlServerFiles`, `SurlServerMessages`, `SurlServerAccounts`) are
  thin wrappers over `ComposedServing.Stores` (`ComposedStores`); each store result that is not a
  success becomes a `SurlSeedRefusedException` (`Store`, `Refusal` = the store's enum member name).
  `ResetAsync`, `SnapshotAsync` (a `SurlSnapshot` wrapping `ComposedSnapshot` and its owning
  server, listing its `Stores`) and `RestoreAsync` (another server's snapshot is an `ArgumentException`), each
  with and without a set of `StoreKind`s (ADR-0195, decision 8, BL-2292; `SurlServerTests.ChosenStores.cs`), go
  straight to the `ComposedStores` member of the same arguments. The `StoreKind` forms are kept for compatibility
  (the published package, ADR-0200 decision 1); `SurlServer.StoreNames.cs` adds `IReadOnlyCollection<StoreName>`
  overloads beside them, `SurlSnapshot.StoreNames` lists every store taken (`Stores` only the built-in ones),
  `SurlEventQuery.StoreName` sits beside `Store` (both given must both match) and `SurlSeedRefusedException.StoreName`
  beside `Store` (BL-2464; `SurlServerTests.StoreNames.cs`). A collection expression of `StoreKind` members still
  picks the `StoreKind` overload, as the identity element conversion is better than `StoreKind` to `StoreName`. The
  `ComposedStoreException` is the
  `InvalidOperationException` a refused reset, snapshot or restore throws. `Files.DeleteAsync` (BL-954) is `ComposedStores.DeleteFileAsync` over `ContentStore.DeleteFileForTheTest`: no fault plan, publishes `Deleted`; no file there is `Absent`. `Files.SetReadOnlyAsync(path, isReadOnly)` (BL-2333, ADR-0198 decision 6) is `ComposedStores.SetFileReadOnlyAsync` over `ContentStore.SetFileReadOnlyForTheTest`: no fault plan, publishes `MadeReadOnly` or `MadeWritable`; no file there is `Absent`; `SurlFolderEntry.IsReadOnly` shows the mark (`SurlServerTests.ReadOnlyFiles.cs`). `Files.SetOwnerAsync(path, ownerId, groupId)` (BL-3132, ADR-0241 decision 6) is `ComposedStores.SetFileOwnerAsync` over `ContentStore.SetOwnerForTheTest`, for a file or a folder; nothing there is `Absent`; `SurlFolderEntry.OwnerId` and `GroupId` show them (`SurlServerTests.FileOwners.cs`). Tests bring clients in
  on one listener of several with `FakeListenerFactory.Accept(scheme, connection)`.
- Start-time seeds (BL-2031, ADR-0158 decisions 3, 4 and 9): `SurlServerOptions.RedisKeys` (`SurlRedisKey`s),
  `DirectoryLdif` and `DnsZones` (`SurlDnsZone`s) add no word. `SurlServerArguments.ThrowIfMisused` refuses a null
  item, an empty key, a database outside 0 to 15, an expiry outside 1 millisecond to 365 days and a null apex or
  zone text. After `ComposeAsync` and the `ExchangeRecordSubscriber`, before serving, `StartTimeSeeds` applies them
  (keys, directory, zones) through `SurlServerKeys`', `SurlServerDirectory`'s and `SurlServerZones`' internal
  `SeedAsync` with `keepOnReset: true`, so `ResetAsync` returns to them and drops every runtime seed. A refusal (a
  store no listen URL serves included) disposes the recording and the composed serving and throws
  `SurlSeedRefusedException` from `StartAsync`, so nothing is bound or locked.
- Memcached items (BL-3048, ADR-0234 decision 11): `SurlServer.MemcachedItems` (`SurlServerMemcachedItems`: `SetAsync`,
  `GetAsync`, `ListAsync`) over `ComposedStores`' memcached members, and `SurlServerOptions.MemcachedItems`
  (`SurlMemcachedSeed`s), checked by `ThrowIfMisused` and applied by `StartTimeSeeds` after the Redis keys, kept on
  reset. A refused seed is a `SurlStoreOperationRefusedException` (store `memcached`, `set_item`), not a
  `SurlSeedRefusedException`, which names a `StoreKind`. Tests: `SurlServerTests.MemcachedItems.cs`, the control
  endpoint's `set_item`, `read_item` and `list_items` included.
- Removing the last server account does not open the server (ADR-0132 amendment 5, BL-1866): without
  `--allow-anonymous` it still asks for a login wherever it did, until `ResetAsync` or `RestoreAsync` returns what
  held at start or at the snapshot. `Accounts.Remove` then writes
  `surl: warning: no local account left; the server still asks for a login wherever it did` to `Log`, the same line
  with `--user-ldap`. `Accounts.HasAccounts` `false` means no account is held.
- Proxy and TLS-SRP accounts (BL-1280, ADR-0170 decision 4): `SurlServer.ProxyAccounts` and `TlsSrpAccounts` (`SurlServerProxyAccounts`, `SurlServerTlsSrpAccounts`) each have `Add` and `Remove` over `ComposedStores`; they throw `InvalidOperationException` when the server holds none (no proxy account, no TLS-SRP). Removing the last proxy account does not open the proxy (ADR-0132 amendment 4): without `--allow-anonymous` it then lets no new client through, and `Remove` writes `surl: warning: no proxy account left; without --allow-anonymous the proxy now lets no new client through` to `Log` (BL-1852). `BoundUrls` lists a proxy listen URL from `AdditionalArguments` after the given ones.
- Hooks (BL-811, ADR-0124 decision 5): `SurlServer.OnEvent` makes an `EventCallbackHook`
  (`h1`, `h2` ...): its own `SurlEventStream` subscription at the default capacity without bytes, a
  pump task that keeps `ExchangeFacts` for each exchange open since it subscribed, so
  `SurlEventFacts.Matches` reads a query as `FindEvents` does, and runs the callback one event at a
  time. A throw is published as `HookFailedEvent` (`Threw`) unless the hook was disposed or the event
  was a callback's failure (`h<n>`, BL-3092); unless disposed or its own failure, the same throw is first given to
  the server's `CallbackFailureLog`
  (BL-3083), which writes a `surl: warning:` line to `Log` (the message escaped by `ExchangeLogEscaping`) and keeps
  the first 100 for `SurlServer.CallbackFailures` (`CallbackFailureCount` counts all). Disposing cancels the callback's token; the server disposes every callback
  on stop. `SurlServerFaults.AddOverride` adds a `ResponseOverrideHook` to the plan through
  `FaultPlan.AddOverride` (Surl.Core) under the next `f<n>`: the decision is started with
  `Task.Factory.StartNew` (so a thrown `OperationCanceledException` stays a failure) and raced
  against `Task.Delay(HookTimeLimit, TimeProvider)`; the answer is re-scoped to the point
  (`ResponseOverrideHook.ToRule`), read by `SurlServerFaults.Read` (the `--fault` reader) and
  checked against `FaultPlan.StageOf`. A timeout, a throw or a refused answer publishes
  `HookFailedEvent` and answers null. `SurlServerOptions.HookTimeLimit` is checked in
  `SurlServerArguments.ThrowIfMisused`.
- Layer-2 items (BL-668, ADR-0101 decisions 2 and 4): `Groups`, `MailDomains`, `Mailboxes`,
  `MailboxFiles`, `MailAliases`, `MailCatchAlls`, `SharedFolders`, `Shares`, `ShareAccess`,
  `Buckets`, `Topics`, `Queues`, `TopicMaps` and `TopicAccess` are `IList<string>`s, each item the
  option's value in `surl`'s own grammar, composed as that option once per item after the faults
  and before the log level; `ConfigFiles` follow as `--config`, then `AdditionalArguments`. A null item or
  a `-` config file is an `ArgumentException`; every grammar refusal is `surl`'s, from the parser.
  Config files are read by `ApiConfigFileSource` through `ReadStartFile` (disk when null). Share
  directories are probed with the host's `CanOpenDataDirectory`.
- Cookies (BL-1675, ADR-0189): `SurlServerOptions.Cookies` is an `IList<string>`, each item a `--set-cookie`
  value composed once per item after `--topic-access`; a null item is an `ArgumentException`, every other refusal
  is `surl`'s. Cookies received over HTTP/1.x, HTTP/2 and HTTP/3 are `SurlEventKind.CookieReceived` events.
- Response headers (BL-2619, ADR-0209): `SurlServerOptions.ResponseHeaders` is an `IList<string>`, each item a `--add-header`
  value (`*=Repr-Digest: sha-256=:AAAA:`) composed once per item after `--set-cookie` and before `--seed`; a null item is an
  `ArgumentException`, every other refusal is `surl`'s. `start_server` has no field for it: `--add-header` travels in `arguments`.
- Client hints (BL-2775, ADR-0226 decision 12): `SurlServerOptions.AcceptClientHints`, `CriticalClientHints` and `ClientHintVariants` (each `IList<string>`, one `--accept-ch`, `--critical-ch` and `--vary` per item, in that order) are composed after `--add-header` and before `--seed`. A null item is an `ArgumentException`; every other refusal is `surl`'s exit 2. `start_server` takes the options in `arguments`, with no new field. Tests: `SurlServerTests.ClientHints.cs`, `SurlServerArgumentsTests.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- PROXY protocol (BL-3098, ADR-0239): `SurlServerOptions.HaproxyProtocol` (`bool`, `--haproxy-protocol`, warns on start) is composed after `--allow-peer-links`. `surl-mcp`'s `start_server` takes it in `arguments`. Tests: `SurlServerTests.ProxyProtocol.cs`.
- TCP forwarding (BL-2666, ADR-0051 Amendment 3): `SurlServerOptions.AllowTcpForwarding` (`bool`, `--allow-tcp-forwarding`, warns on start) and
  `SurlServerOptions.TcpForwardingDestinations` (`IReadOnlyList<string>`, one `--tcp-forwarding-destination` per item) make an SSH
  server a bastion to loopback or the listed destinations; composed after `--throwaway-hostkey`. A null item is an
  `ArgumentException`; a list without the switch, or a text that is not a destination, is `surl`'s own refusal. `start_server`
  takes both in `arguments` and refuses a destination other than loopback unless `surl-mcp` was started with `--allow-non-loopback`. Events are `SurlEventKind.SshForwardedChannel` (BL-2802; the record lives in `Surl.Protocol.Abstractions`). Test: `SurlServerTests.SshForwardingRelay.cs` drives the SSH test client of `Surl.Protocol.Ssh.UnitTests`, linked into `Surl.Api.UnitTests`, through the fake `sftp` listener to a real loopback echo listener.
- OAuth 2.0 token endpoint (BL-2629, ADR-0211 decisions 3 and 7): `SurlServerOptions.OAuth2Clients` (`IList<SurlOAuth2Client>`, each
  `SurlOAuth2Client(Id, Secret)`, one `--oauth2-client id:secret` per item), `OAuth2TokenPath` (`--oauth2-token-path`),
  `OAuth2TokenLifetime` (`TimeSpan?`, whole seconds, `--oauth2-token-lifetime`) and `OAuth2AllowPlainHttp` (`--oauth2-allow-http`, a
  loosening that warns), composed after `--add-header` and before `--seed`. A null item, a null id or secret, an id with `:` or a
  fractional-second lifetime is an `ArgumentException` whose text names no secret; every other refusal is `surl`'s (which never echoes
  one). `SurlOAuth2Client.ToString` omits the secret, as `SurlAccount.ToString` omits a password. Lifetimes run on `TimeProvider`, so a
  test advances `ManualTimeProvider` past `OAuth2TokenLifetime` to expire a token. `start_server` takes the `--oauth2-*` options in `arguments`, with no new field.
- OpenID Connect (BL-2638, ADR-0211 decisions 4, 7 and 8; `OAuth2OpenIdArguments`): `OAuth2PublicClients` (`IList<string>`, `--oauth2-public-client`),
  `OAuth2RedirectUris` (`SurlOAuth2RedirectUri(ClientId, Uri)`, `--oauth2-redirect-uri id=uri`), `OAuth2Users`
  (`SurlOAuth2User(Account, Claims)`, `--oauth2-user account;claim=value`), `OAuth2SigningKey` (PEM text, so a test needs no file),
  `OAuth2Issuer`, `OAuth2TokenFormat` (`SurlOAuth2TokenFormat?`, `Opaque` or `Jwt`), `OAuth2RefreshLifetime` (`TimeSpan?`, whole seconds),
  `OAuth2AllowPlainPkce` (a loosening that warns) and `OAuth2Seed` (`long?`, a loosening that warns; not `RandomSeed`), composed after
  `--oauth2-allow-http`. A PEM is given to the parser as `--oauth2-signing-key surl-api-oauth2-signing-key.pem`, and
  `ReadStartFileWithSigningKey` wraps the host's start-file reader so that one path is answered from memory (anything else as before; no
  PEM leaves the reader untouched); the PEM is never in an exception, event or log, and a bad key is `surl`'s `(58)` naming only that path. A null
  item, an id with `:` (public client) or `=` (redirect URI), an empty account or a `;` or `=` that the grammar would misread, an empty
  PEM, or a fractional-second refresh lifetime is an `ArgumentException` naming the property; every other refusal is `surl`'s. Tests:
  `SurlServerTests.OpenIdConnect.cs` (discovery, the code flow with the RFC 7636 Appendix B verifier, a device flow approved with
  `RunStoreOperationAsync`, a refresh), `StartServerToolTests` in `Surl.Mcp.UnitTests` (the same through `start_server` arguments and `run_store_operation`).
- WebDAV (BL-2654, ADR-0213): `SurlServerOptions.WebDav` (`bool`, `--webdav`, off by default) lets the HTTP servers answer `OPTIONS` and
  `PROPFIND`; composed after `--list-directories`. It is a loosening that warns on start when `ListDirectories` is off. Writes use the
  existing `AllowUploads`. `start_server` takes `--webdav` in `arguments`, with no new field (`SurlServerTests.WebDav.cs`).
- OTLP receiver (BL-2647, ADR-0212 decision 10): `SurlServerOptions.OtlpReceiver` (`bool`, `--otlp-receiver`, off by default) makes the HTTP/1.x, HTTP/2 and HTTP/3
  servers answer an OTLP/HTTP export on `/v1/traces`, `/v1/metrics` and `/v1/logs`, and `OtlpPathPrefix` (`string?`, `--otlp-path-prefix`) sets the path they sit under; composed after
  `--webdav`. A prefix `surl` refuses (its `OtlpReceiverOptionReader.ReadPrefix`, shared through `InternalsVisibleTo`) or one given without the receiver is an `ArgumentException`
  naming `OtlpPathPrefix`. The login still applies, so a test sets `AllowAnonymous`. A test reads what was posted with `RunStoreOperationAsync(new StoreName("otlp"), "read_spans" | "read_metrics" | "read_logs" | "list_exports", ...)`
  and waits with `WaitForEventAsync` on a `StoreChangedEvent` of store `otlp`. `start_server` takes both options in `arguments`, with no new field. Tests: `SurlServerTests.Otlp.cs`,
  `SurlServerArgumentsTests.Otlp.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Resumable uploads (BL-2727, ADR-0221 decision 11; `ResumableUploadArguments`): `SurlServerOptions.ResumableUploads` (`bool`, `--resumable-uploads`, off by default) makes the HTTP and HTTP/3 servers accept tus 1.0.0 and draft resumable uploads
  and registers the `uploads` store, and `ResumableUploadLifetimeSeconds` (`int?`, 1 to 604800, `--resumable-upload-lifetime`) sets how long an untouched upload lives; composed after `--otlp-path-prefix`. `ResumableUploads` without `AllowUploads`, a lifetime
  without `ResumableUploads` or one out of range is an `ArgumentException` naming the property. A test breaks an append on purpose with `SurlFault.DropConnection() with { AfterReceivedBytes = 4, Command = "PATCH", Times = 1 }` (BL-2813; the recipe's
  `after-bytes` counts bytes sent and is refused with `command`), reads the offset with `HEAD`, resumes with a `PATCH`, and reads the finished file with `Files.ReadAsync`; `RunStoreOperationAsync(new StoreName("uploads"), "list_uploads" | "read_upload" | "seed_upload" | "cancel_upload", ...)` reaches uploads in progress.
  `start_server` takes both options and `--fault` in `arguments`, with no new field. Tests: `SurlServerTests.ResumableUploads.cs`, `SurlServerArgumentsTests.ResumableUploads.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Seeds (BL-2612, ADR-0201 amendment 2026-12-11): `SurlServerOptions.Seeds` is an `IList<string>`, each item a `--seed`
  value (`routes:add_route;method=POST;path=/graphql;...`) composed once per item after `--set-cookie` and before
  `--log-level`; seeds in `AdditionalArguments` apply after these. A null item is an `ArgumentException`, every other
  refusal is `surl`'s. As on `surl`, a seed is gone after a reset unless it says `keep_on_reset`.
- A test's own stores (BL-2476, ADR-0200 decision 4; the wiki's "Adding a store" is the walk-through, `StandInCustomStoreRecipeTests`
  the recipe): `SurlServerOptions.Stores` holds `SurlStoreRegistration(Name, Create)` records, listed beside
  `SurlServerOptions.ProtocolServers`. `Create` takes `SurlProtocolServices`, whose `GetStore<T>()` forwards to
  `ComposedProtocolServices.GetStore<T>()` and whose `Events` is where the store publishes its changes.
  `CustomProtocolServers` hands the records to the composition as `AdditionalStores`; a null entry is an `ArgumentException` from
  `ThrowIfMisused`, and the composition's registration refusals (`(2) The store ...`, one line) are rethrown by
  `ThrowIfStoreRegistrationRefused` as `ArgumentException` (parameter `options`) with the same text, found by
  `SurlStartFailure.IsStoreRegistrationRefusal` (BL-2514), never by the text. The store then resets, snapshots and restores by name.
- A store's operations as data (BL-2486, ADR-0200 decision 5; `SurlServer.StoreOperations.cs`): `SurlServer.DescribeStores()`
  returns one `SurlStoreDescription(Store, Operations)` for each held store that describes at least one operation, and
  `SurlServer.RunStoreOperationAsync(StoreName, operation, arguments, cancellationToken)` runs one, as the control
  endpoint's `POST /v1/stores/{store}/operations/{operation}` does, writing the result through `JsonStoreResultWriter` into a
  `SurlStoreResult(Store, Operation, Kind, Json)`. The arguments are checked first. An unknown store or operation is a
  `SurlNotFoundException`, a wrong argument an `ArgumentException`, a store's own refusal a
  `SurlStoreOperationRefusedException`, a stopped server an `ObjectDisposedException`. The seed operations publish `Seeded`
  and never consult the fault plan. There is no `--seed` equivalent in `SurlServerOptions`: a test seeds after `StartAsync`.
- Finding a store change by name (BL-2492, ADR-0200 decision 6): `SurlEventQuery.Change` (a `StoreChangeName`; a well-known
  `StoreChange` converts) filters beside `Store`, `StoreName` and `Name`, all of those given having to match, and for an
  exchange one of its store changes must do so; `SurlServer.FindEvents` and `WaitForEventAsync` apply it.
  Tests: `SurlEventQueryChangeTests`.
- A test's own protocol servers (BL-813, ADR-0124 decision 2): `SurlServerOptions.ProtocolServers` holds
  `SurlProtocolServer(Scheme, Create)` records; `Create` takes `SurlProtocolServices` (the content store, mail
  store, message bus, `AuthenticationPolicy` and `TimeProvider` of `ComposedProtocolServices`). `CustomProtocolServers.Of`
  refuses (as `ArgumentException`) a scheme in `SchemeDefaultPorts`, `ExtendedSchemeDefaultPorts` or either
  registration list, a duplicate or a non-URI scheme, takes each listen URL whose text before `://` names a custom
  scheme out of what `Surl.Cli` parses, reads it with `System.Uri` (port required, no user, path, query or
  fragment; IPv6 brackets removed) into a `ListenUrl`, and hands one `AdditionalProtocolServer` per custom server to
  the composition. With no built-in listen URL left, `surl` parses `http://127.0.0.1:0` and the parsed command line's
  `ListenUrls` is emptied. `BoundUrls` is put back in the order given (`InOrderGiven`), since the composition serves
  custom listen URLs last. A fault rule scoped to a custom listener or scheme is read by `surl`'s reader with a
  stand-in (`http://127.0.0.1:0`, `http`) and gets its own scope back (`WithScopeOf` at start, `Read` while
  serving); an `error` rule scoped so is refused unless the server declares `FitsErrorReply`
  (BL-1287, ADR-0172): then `ToReadable` checks the rule's `reply` with the predicate (a misfit or a throw is an
  `ArgumentException` naming the rule), reads it with the stand-in reply `500`, and `WithScopeOf`/`Read` put the real
  `reply` back; `ResponseOverrideHook.ToRule` does the same for an `AddOverride` error answer at a custom-scheme
  point (a refusal is a `HookFailedEvent`). Any custom scope in `AdditionalArguments` is refused (`surl`'s reader). `SurlProtocolServer.IsImplicitTls` (BL-2540, ADR-0203) marks each of its listen URLs `IsImplicitTls` in `CustomProtocolServers.Of`; the composition then needs a certificate (58 without) and secures the connection (`SurlServerTests.ProtocolServerImplicitTls.cs`).
- Named pipe (BL-2839, ADR-0217 decisions 5 and 7): `SurlServerOptions.NamedPipe` (`string?`, composed as `--named-pipe` before `--control`) puts the
  one listen URL on a Windows pipe; every refusal is `surl`'s (exit 2 for the grammar and the combination, 45 off Windows with
  `(45) Windows named pipes exist only on Windows`, 45 for a pipe that exists). `BoundUrls` keeps the listen URL (`http://localhost/`) and
  `SurlServer.BoundNamedPipe` is `\\.\pipe\<name>` with a `*` resolved (null with no pipe), taken from the bound listen URLs. Tests:
  `SurlServerTests.NamedPipe.cs` (the real pipe is `[OSCondition(OperatingSystems.Windows)]`, the off-Windows refusal its excluded twin).
- VM socket (BL-2847, ADR-0218 decisions 6 to 8): `SurlServerOptions.VmSocket` (`string?`, composed as `--vm-socket` after `--named-pipe`) puts the one
  listen URL on a Hyper-V socket or vsock; every refusal is `surl`'s (exit 2 for the grammar and the combination with `UnixSocket` or `NamedPipe`, 45 for
  `hyperv:` off Windows and `vsock:` off Linux, a missing family or an unregistered Hyper-V service), and the `any` forms warn on `Log`. `BoundUrls` keeps
  the listen URL and `SurlServer.BoundVmSocket` is `VmSocketAddress.VmSocketText` of the bound listen URL (a vsock `*` resolved; null with none). Nothing
  here reads or writes the registry. Tests: `SurlServerTests.VmSocket.cs`, `SurlServerArgumentsTests.WebDav.cs` (the real sockets are Integration, BL-2848).
- Oblivious DoH (BL-2735, ADR-0222 decision 6; `ObliviousDohArguments`): `SurlServerOptions.OdohTarget` (`--odoh-target`), `OdohProxy` (`--odoh-proxy`),
  `OdohKey` (the private key's 64 hex digits as a string, `--odoh-key`), `OdohSeed` (`long?`, `--odoh-seed`, warns) and `OdohProxyInsecure`
  (`--odoh-proxy-insecure`, warns), composed after `--vm-socket`. The key is given to the parser as `--odoh-key surl-api-odoh-key.hex`, and
  `ReadStartFileWithKey` wraps the start-file reader so that one path is answered from memory (as the OpenID signing key is); the key is in no
  exception, event or log, and a bad key is `surl`'s `(37)` naming only that path. An empty `OdohKey` is an `ArgumentException`; every other
  refusal is `surl`'s. A test sets `AreExtensionsTurnedOn = true` and gives `--dns-transport https` in `AdditionalArguments` (the DoH listener is
  implicit TLS, so the fake connection is `new FakeConnection(bytes, carriesTls: true)`). Tests: `SurlServerTests.ObliviousDoh.cs` (a sealed
  query on the fake listener; two real instances for the proxy), `SurlServerArgumentsTests.ObliviousDoh.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Privacy Pass (BL-2751, ADR-0224 decision 7; `PrivacyPassArguments`): `SurlServerOptions.PrivacyPassIssuer` (`--privacy-pass-issuer`), `PrivacyPassIssuerPath`, `PrivacyPassIssuerName`,
  `PrivacyPassKey` (the issuer's PEM as a string) and `PrivacyPassTokenKey` (PEM or base64url, public) are composed after `--masque-*`; `PrivacyPassTypes` (`IList<int>`, `--privacy-pass-type`; BL-2812) and `PrivacyPassVoprfKey` (the type 1 secret key as hex, held in memory at `PrivacyPassArguments.VoprfKeyPath`), `PrivacyPassSeed` (`long?`, `--privacy-pass-seed`, warns) and
  `RequirePrivateTokenPaths` (`IList<string>`, one `--require-private-token` each). The keys are given to the parser as `--privacy-pass-key surl-api-privacy-pass-key.pem` and
  `--privacy-pass-token-key surl-api-privacy-pass-token-key.pem`, answered from memory by `ReadStartFileWithKeys`; no key is in any exception, event or log, and a bad key is `surl`'s `(37)` naming only that path.
  An empty key or a null path is an `ArgumentException`; every other refusal is `surl`'s. The issuer's POST is anonymous, so a test sets `AllowAnonymous`. Tests: `SurlServerTests.PrivacyPass.cs`
  (challenge, blind token request, redemption once, replay refused; `privacy_pass` `mint_token`, `list_spent`, `forget_spent`), `SurlServerArgumentsTests.PrivacyPass.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Oblivious HTTP (BL-2682, ADR-0215 decision 7 and Amendment 4; `ObliviousHttpArguments`): `SurlServerOptions.OhttpGatewayPath` (`--ohttp-gateway`), `OhttpRelays` (`IList<SurlObliviousRelay>`, `SurlObliviousRelay(Path, GatewayUrl)`, one `--ohttp-relay path=url` each), `OhttpKey` (the X25519 private key's 64 hex digits as a string, given to the parser as `--ohttp-key surl-api-ohttp-key.hex` and answered from memory by `ReadStartFileWithKey`; never in an exception, event or log), `OhttpSeed` (`long?`, `--ohttp-seed`, warns) and `OhttpRelayInsecure` (`--ohttp-relay-insecure`, warns), composed after `--require-private-token`. An empty key or a null relay is an `ArgumentException`; every other refusal is `surl`'s. A relay reaches loopback only unless `--proxy-allow-origin` is in `AdditionalArguments`; `surl-mcp` needs no extra check for it. The outer POST is anonymous, so a test sets `AllowAnonymous`. Tests: `SurlServerTests.ObliviousHttp.cs` (real loopback instances; a client from `ObliviousGatewayTestClient` seals a GET to the served key; a relay in front of a gateway; the 502 beyond loopback), `SurlServerArgumentsTests.ObliviousHttp.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- WireGuard peer (BL-2714, ADR-0219 decision 7; `WireGuardArguments`): `SurlServerOptions.WireGuardPrivateKey` (the key's base64 as a string, `--wireguard-private-key surl-api-wireguard-private-key.txt`, answered from memory by `ReadStartFileWithKeys`), `WireGuardPeers` (`IList<SurlWireGuardPeer>`: `PublicKey`, `ClientAddress`, `PresharedKey`; one `--wireguard-peer key[,address]` each and, with a preshared key, `--wireguard-preshared-key key=surl-api-wireguard-preshared-key-<index>.txt` from memory), `WireGuardAddress` (`--wireguard-address`), `WireGuardMtu` (`int?`), `WireGuardAcceptAnyPeer` (loosening, warns: an unlisted client opens a tunnel with no preshared key and no address limit) and `WireGuardSeed` (`long?`, warns), composed after `--ohttp-*`. No key is in any exception, event or log (`SurlWireGuardPeer.ToString` omits the preshared key); a null peer or public key and an empty key or address are `ArgumentException`s, every other refusal is `surl`'s (exit 2). `SurlServer.WireGuardPublicKey` (base64, from `ComposedServing.WireGuardPublicKey`; null without a `wireguard` listen URL) gives a test its initiator's target; the log also carries `wireguard public key:` when the key was made at start. A test sets `AreExtensionsTurnedOn = true`, and a listen URL whose host is the tunnel address (default `10.77.0.1`) binds inside the tunnel. Tests: `SurlServerTests.WireGuard.cs` (`WireGuardTestClient`, linked from `Surl.Composition.UnitTests`, handshakes through `FakeListenerFactory.DatagramFlows` and fetches a file over HTTP inside the tunnel), `SurlServerArgumentsTests.WireGuard.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Compression dictionaries (BL-2672, ADR-0214 decision 9; `CompressionDictionaryArguments`): `SurlServerOptions.CompressionDictionaries` (`IList<SurlCompressionDictionary>`: `Path`, `Match`, `MatchDestinations`, `Id`), one `--compression-dictionary` each with `;` `=` `%` percent-encoded, composed after `--ohttp-*`. The dictionary and the pages are ordinary `Files`; a request naming the dictionary's SHA-256 in `Available-Dictionary` (RFC 9842 section 2.2) and offering `dcz` gets a `dcz` body. A null item, an empty path or an empty or comma-holding destination is an `ArgumentException`; every other refusal is `surl`'s. `start_server` takes the option in `arguments`. Tests: `SurlServerTests.CompressionDictionary.cs`, `SurlServerArgumentsTests.CompressionDictionary.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- WebSocket (BL-2769, ADR-0225 decision 6; `WebSocketArguments`): `SurlServerOptions.WebSocketEcho` (`bool`, `--ws-echo`), `WebSocketSubprotocols` (`IList<string>`, one `--ws-subprotocol` each: `graphql-transport-ws`, `wamp.2.json` or `v12.stomp`) and `RequireWebSocketSubprotocol` (`bool`, `--ws-subprotocol-required`), composed after `--wireguard-*`. A null subprotocol is an `ArgumentException`; every other refusal (unknown name, no `ws` or `wss` listen URL, required without a subprotocol) is `surl`'s exit 2. Tests: `SurlServerTests.WebSocket.cs` (graphql-transport-ws `connection_ack` and `next`, echo, required 400), `SurlServerArgumentsTests.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- WebSocket extended CONNECT (BL-2881, ADR-0227 decision 5; `WebSocketArguments`): `SurlServerOptions.WebSocketExtendedConnect` (`IList<string>`, one `--ws-extended-connect` each, `h2` or `h3`), composed after `--ws-subprotocol-required`. A null item is an `ArgumentException`; every other refusal (unknown value, no `ws` or `wss` listen URL, `h3` without an `https` listen URL and `--http3` in `AdditionalArguments`) is `surl`'s exit 2. Tests: `SurlServerArgumentsTests.cs`; the proof through the fake listener and `start_server` is BL-2782's.
- DPoP (BL-2742, ADR-0223 decision 8): `SurlServerOptions.DpopRequired` (`bool`, `--dpop-required`, composed after `--allow-plaintext-auth`; it only tightens, so it does not warn) takes every token only as `Authorization: DPoP <token>` with one valid proof; a Bearer token and a replayed proof are `401`. BL-2906 adds the shaping members, composed after `--dpop-required`: `DpopBind` (`IList<string>`, one `--dpop-bind` thumbprint each), `DpopNonce` (`bool`), `DpopNonceLifetimeSeconds` and `DpopIatWindowSeconds` (`int?`), `DpopAlgorithms` (`IList<string>`, one `--dpop-alg` each) and `DpopSeed` (`long?`, warns); a null item is an `ArgumentException`, every other refusal (bad thumbprint, range, name, a member without its partner) is `surl`'s exit 2; tests in `SurlServerArgumentsTests.DpopShaping.cs`. A test gives `Accounts` an entry with an empty user name (or an OAuth 2.0 client); no token to take is `surl`'s refusal of the start. Tests: `SurlServerTests.Dpop.cs` (valid proof served, replay `invalid_dpop_proof`, Bearer refused, no token refused; helpers in `SurlServerTests.DpopReset.cs`), `SurlServerArgumentsTests.Dpop.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Server-sent events (BL-2720, ADR-0220 decision 11): `SurlServerOptions.EventStreams` (`IReadOnlyList<SurlSseStream>`: `Path`, `Events`
  as event-stream text, `Open`, `RetryMilliseconds`, `KeepAliveMilliseconds`, `PaceMilliseconds`; named `SurlSseStream` because
  `Surl.Core` already has `SurlEventStream`) adds no word. `StartTimeSeeds` applies each, after the DNS zones, through
  `SurlServerEventStreams` as the `sse` store's `add_stream` with `keep_on_reset`, in process, so the text has no 4,096-character
  seed limit. A refusal, or a stream with no `http`/`https` listen URL, is a `SurlServerStartException` (`FailedInit`, line
  `EventStreams[n]: <reason>`) and starts nothing. A test then adds events live with `RunStoreOperationAsync` (`add_event`,
  `end_stream`). `start_server` takes `--sse` in `arguments`, its file confined to the root, with no new field. Tests:
  `SurlServerTests.ServerSentEvents.cs`, `SurlServerArgumentsTests.ServerSentEvents.cs`, `StartServerToolTests` in `Surl.Mcp.UnitTests`.
- Control endpoint (BL-1176, ADR-0124 decision 7): `ControlListenUrl` and `ControlTokenFile` are composed as `--control` and `--control-token-file` (so every refusal is `surl`'s, a `SurlServerStartException`); `SurlServer.ControlUrl` is `ComposedServing.ControlListenUrl` once bound, null without them. The token file is read through `ReadStartFile`.
- ECH (BL-3106, ADR-0240 decision 4): `EchKeyFiles` and `ThrowawayEchKeyPublicName` are composed as `--ech-key` and `--throwaway-ech-key`; `SurlServer.EchConfigListBase64` is `ComposedServing.EchConfigListBase64`, the served list at every log level. Tests: `SurlServerTests.Ech.cs`.
- `SurlServerHostSeams.ReadStartFile` is handed to the composition's `ReadStartFile`, so tests
  give the files it reads in memory (`ApiTestSeams.StartFiles`), the `--user-file`, `--hostkey`,
  `--cert`, `--key` and `--cacert` files among them; `SurlServerCompositionSeams.ReadStartFile`
  lists them all.

## What it references

`Surl.Composition`, `Surl.Cli`, `Surl.Content`, `Surl.Core` (`SurlEventStream`), `Surl.Networking`
(`SocketListenerFactory`), `Surl.Output` and `Surl.Protocol.Abstractions`. It is a composition root: no protocol server or
horizontal library may reference it (ADR-0099 decision 11).

## How it is tested

`Application/Surl.Api.UnitTests`, with no network beyond loopback: `SurlServerHostSeams` is the
internal seam, and most tests start servers through `ApiTestSeams` - a `FakeListenerFactory`
that binds nothing and reports port 49731, an in-memory data directory, an in-memory lock table
that refuses a second start on a held data directory with 124 as `DataDirectoryLock` does, and
`SURL_EXTENSIONS=0`. `SurlServerHostSeams.Production` is what the public `StartAsync` uses:
socket listeners, `DataDirectoryProbe.CanOpen`, `DataDirectoryLock.Take` and the process's
environment. The tests that call the public `StartAsync(options, token)` use those production
seams and bind real loopback sockets; they are fast tests, not `Integration`
(`SurlServerTests.KafkaOverTls.cs` connects a `TcpClient` and `SslStream` to the bound port;
`SurlServerTests.SelfSignedCertificate.cs` and `SurlServerTests.cs` also call it).

A test that needs an extended server (STOMP) sets `AreExtensionsTurnedOn = true` on its options, which overrides the seams' `SURL_EXTENSIONS=0`. The STOMP broker refuses a CONNECT without `login`/`passcode` when no policy loosens it, so such a test seeds an account (`StoreOptions`) and logs in as it; a queue exists for `Messages.EnqueueAsync` only after a client SENDs or SUBSCRIBEs to `/queue/<name>`.

The MASQUE proxy (BL-2691, ADR-0216 decision 7) is the extended scheme `masque`: a listen URL `masque://127.0.0.1:0/` binds UDP (HTTP/3) and TCP (HTTP/1.1 `Upgrade` over TLS) on one port, with
`AreExtensionsTurnedOn = true` and `SelfSigned` (or `CertificateFile` and `KeyFile`; none is exit 58, `CertificateProblem`). Its login (`-U`, `--proxy-user-file`) and its relay targets (`--proxy-allow-origin`, loopback only
without it) go in `AdditionalArguments`; `--masque-address` and `--masque-client-address` are `SurlServerOptions.MasqueAddress` and
`MasqueClientAddress` (BL-2797, `MasqueArguments`: `string?` IPv4 texts composed after the `--odoh-*` words; a value that is no IPv4 address
is an `ArgumentException`, every other refusal is `surl`'s, exit 2; `start_server` takes both in `arguments`; BL-2883: they set the CONNECT-IP tunnel's addresses, and a listen URL whose host is `MasqueAddress` binds inside the tunnel, not on a socket). `FakeListenerFactory`'s datagram listener never delivers a flow, so `SurlServerTests.Masque.cs`
proves the start, the bound URL, the refusals and the stop, not a tunnel; a `MasqueTunnelEvent` needs a client that reaches the proxy, either a QUIC client on the UDP port (HTTP/3) or a TLS-over-TCP client on the TCP port (an HTTP/1.1 `Upgrade`) (BL-2801, BL-2866).


