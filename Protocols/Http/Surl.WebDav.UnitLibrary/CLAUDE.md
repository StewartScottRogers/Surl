# Surl.WebDav.UnitLibrary

Phase 4. The WebDAV answers the HTTP server hosts (ADR-0213), kind A under ADR-0210: RFC 4918 is the oracle and
the Curl port is never a client.

- `PropfindAnswerer` (BL-2651) - public: takes a `WebDavRequest` (the request path as the request carries it, the
  `Depth` field, the body bytes, the `ContentCaller`) and returns a `WebDavAnswer` (status, fields, body). It reads
  a `PROPFIND` body (empty, `allprop`, `propname` or `prop`), the `Depth` field and the content store's view of the
  path, and writes the `207 Multi-Status` body of RFC 4918 sections 9.1 and 13. `Depth: 0` is the resource alone,
  `Depth: 1` it and its direct members; `infinity` or no `Depth` is `403` with the `propfind-finite-depth`
  precondition. Members come from `ContentStore.ListDirectoryWhateverTheListingSwitchSays`, so hidden entries are
  left out as `GET` would refuse them. A plain error (`400`, `404`, `413`, `507`) has an empty body: the HTTP server
  writes its own error text for it.
- `MkcolAnswerer` (BL-2657) - public: `Answer(WebDavRequest)` makes one folder with `ContentStore.CreateDirectory`:
  `201` (with `Content-Length: 0`), `405` when the path is taken, `409` with no parent, `415` with a body, `403` when
  the store refuses. `DeleteAnswerer` (BL-2657) - public: removes a file (`204`, `403` for a read-only one, `404`
  when missing) or a folder member by member, folder last, by a loop here (the store has no recursive delete): `204`,
  or `207` naming each member that stayed with `403`, no ancestor named; `Depth` other than `infinity` on a folder is
  `400`, the served root is `403`; at most 64 levels and 10,000 named members. Both answer a malformed path `400`, a
  `..` (also percent-encoded) or other refused path `403` and a path over 2,048 characters `414` (`WebDavWriteTarget`).
  A success has no body and a plain error has none either: the HTTP server must tell them apart by status when it
  wires these in. `PUT` is not here: it stays in the HTTP server's answerer (ADR-0213 decision 2), which already
  answers `409` for a missing parent and `507` for `out-of-space`.
- `ProppatchAnswerer` (BL-2659) - public: `Answer(WebDavRequest)` reads a `propertyupdate` body (`set` and `remove`
  in order) and keeps dead properties in a `WebDavState`. Always `207` with one `D:response`, one `propstat` per status in
  ascending status order. All or nothing: when all can be applied each is `200`; a property in `DAV:` is `403` with the
  `cannot-modify-protected-property` precondition and the rest `424`; a value over 8,192 bytes, a 65th property on a
  resource or a 10,001st in all is `507` for that instruction and the rest `424`; nothing changes unless all are `200`. A
  `remove` of a missing property succeeds. `413` for a body over 1 MiB, `400` for a body that is not a `propertyupdate`,
  `404` for a missing path. Whether writes are allowed at all stays the HTTP server's rule. A share the caller may only
  read is not detected here (`ContentPathMapping.DeniesWrites` is internal to `Surl.Content`).
- `WebDavState` (BL-2659) - public: one per server instance, no static state, thread safe. Dead properties keyed by the
  resource's href without a trailing slash (`WebDavHref.KeyOf`): `PropertiesOf`, `Apply` (all or nothing, returns the
  index of the first refused `set` or -1), `DropTree`, `Reset`, `Snapshot` and `Restore` (`WebDavStateSnapshot`,
  `DeadPropertyEntry`). `PropfindAnswerer` and `DeleteAnswerer` take it as an optional second argument: `PROPFIND` lists
  dead properties after the live ones, `DELETE` drops them with the resource. `WebDavState.Changed` (BL-2786) raises a
  `WebDavStateChange` (`WebDavChangeKind` `Written`, `Deleted` or `Seeded`, and the resource key: never a token or a value)
  for each set, copy, move, drop, lock grant, refresh, release and expiry, while the state's lock is held; `Apply` takes
  `seeded: true` for a store operation's seed; `KeyOfPath` turns a decoded path into a key; `WebDavLockTable.ReleaseByToken` frees
  a lock whoever made it. A change carries the `ExchangeId` of the request that made it (BL-3002): the answerers pass
  `request.Caller.ExchangeId` to the state's methods, and a lock's expiry, a store operation and a test leave it null. `Surl.Composition.Stores`' `WebDavStoreRegistration` registers the state as the `webdav` store.
- Locks (BL-2660) - `WebDavState.Locks` is a `WebDavLockTable` (public): exclusive and shared write locks, `Depth` 0 or
  infinity, tokens `urn:uuid:` from the injected `IIdentifierRandom` (`new WebDavState(timeProvider, random)`), expiry on
  the injected `TimeProvider`, at most 10,000. `Timeout: Second-N` is granted up to 3,600 s, else 600 s. Reset drops locks,
  a snapshot keeps them with absolute expiry (`WebDavStateSnapshot.Locks`), `DropTree` drops them with the resource.
  `LockAnswerer.AnswerAsync` (public): a body makes a lock (`200`, or `201` for a missing path, which gets an empty file;
  `423` on a conflict; `Lock-Token` field and a `prop`/`lockdiscovery` body); no body refreshes by the token in `If`
  (`400` no `If`, `412` unknown token). `UnlockAnswerer.Answer` (public): `204`, `409` with
  `lock-token-matches-request-uri`, `403` for another account's lock, `400` for a bad `Lock-Token`. `WebDavLockGuard`
  (public) judges a write against `If` (RFC 4918 section 10.4: tagged and untagged lists, `Not`, state tokens, entity
  tags): `423` with `lock-token-submitted`, `412` when no list for the resource holds, `400` for a malformed `If`;
  `DeleteAnswerer`, `MkcolAnswerer` (both with the optional state) and `ProppatchAnswerer` use it, and the HTTP server calls
  it for `PUT` (BL-2786 and the dispatch task wire it). `PROPFIND` lists `supportedlock` and `lockdiscovery` when given the
  state. `WebDavRequest` gained the optional `IfField`, `LockTokenField` and `TimeoutField`. A lock in the way that is on a
  descendant, and only such locks, is answered `207` (BL-2856): a `LOCK` with `Depth: infinity` names each locked descendant
  with `HTTP/1.1 423 Locked` and the Request-URI (with a trailing slash) with `424 Failed Dependency` (RFC 4918 section 9.10.3,
  example 9.10.9); a `DELETE` of a folder names each locked member not submitted in `If` with `423` and nothing else, no `424`
  (section 9.6.1), and deletes nothing. A lock on the resource itself or above it stays the plain `423` with
  `lock-token-submitted`. `WebDavLockTable.TryGrant` has an overload that returns the conflicting locks; `WebDavLockGuard.RefusalOf`
  takes `descendantLocksAsMultistatus` (only `DELETE` sets it; `MOVE`/`COPY` still answer a plain `423`, BL-2658 may use it).
- `CopyMoveAnswerer` (BL-2658) - public: `AnswerCopyAsync` and `AnswerMoveAsync` take a `WebDavRequest` with the new optional
  `DestinationField`, `OverwriteField` and `HostField`. `Destination` is required (`400`), an absolute path or an `http(s)` URI whose
  authority equals `HostField` (else `502`); `Overwrite` `T` (default) or `F` (`412` over an existing destination, else `400` for
  other values); `201` new, `204` replaced (the old destination is deleted as `DELETE` does), `404` source, `409` no folder above the
  destination, `403` same resource or one inside the other, also once peer-made links are followed
  (`ContentStore.DoPlacesOverlap`, BL-3212). `COPY` of a folder takes `Depth` 0 (empty folder) or infinity, `MOVE`
  only infinity (`400` otherwise). A folder is copied by walking it (64 levels, 10,000 named failures, `207` with `403`/`507` per
  member); a file is copied through memory. `MOVE` is `RenameEntry`, else copy then delete the source. Dead properties go with
  each copied resource (`507` if the state is full) and are re-keyed by a rename. With a `WebDavState`, the destination (and the
  source for `MOVE`) must have its locks submitted: the destination is judged by tagged `If` lists only (`WebDavLockGuard.RefusalOf`
  gained `untaggedListsApply`).
- `WebDavRequest`, `WebDavAnswer`, `DeadPropertyInstruction` - public. No `HttpRequest`, no `HttpAnswer`, no socket: the library never learns
  which HTTP version carried the request.
- Peer-made links (ADR-0242 decisions 5 and 8, BL-3188): no walk enters a folder reached through one. `PROPFIND` lists it
  as a member; a folder `COPY` leaves it out; a folder `DELETE` removes every link in it, dangling ones too
  (`ContentStore.ListPeerLinksWhateverTheListingSwitchSays`), and leaves the targets. `DELETE` and `MOVE` of a link, live
  or dangling, with or without a trailing `/`, act on the link (`WebDavWriteTarget.OfLinkItselfOr`).
- Peer-made links keep no state of their own (ADR-0242 amendment 2, BL-3222): dead properties and locks are kept under
  the path the links lead to (`WebDavPlace`, `ContentStore.RequestPathThroughPeerLinks`), so a link and its target share
  them. `DELETE` and `MOVE` of a link leave them with the target and need its lock token. A lock on a folder above a link
  still stands in the way through the link. An answer never names a link's target: a lock is shown under the requested
  path. `WebDavLockGuard` takes the store as an optional second argument; the HTTP server passes it for `PUT`.- `PropfindBodyReader`, `WebDavDepthField`, `WebDavHref`, `WebDavResource`, `MultistatusWriter`, `WebDavNames` -
  internal, visible to `Surl.WebDav.UnitTests` only.

`System.Xml` only: `XmlReader` with `DtdProcessing.Prohibit` and no resolver, at most 1 MiB of body, 64 levels of
elements and 1,000 `prop` children, and `XDocument` written through an `XmlWriter`, so it is native AOT-safe. No DTD
and no external entity is ever read; no exception text is ever in an answer.

References `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Content.UnitLibrary` only (ADR-0213 decision 1);
never a protocol server. `getetag` is `ContentFileStatus.StrongETag()`, the tag `GET` answers.
