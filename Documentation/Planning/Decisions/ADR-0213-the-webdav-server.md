# ADR-0213 — The WebDAV server the HTTP server hosts: read-only PROPFIND first, then writes and locks

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2650, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 14 and 25).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3, [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md)
  (decision 6: identifiers come from `IIdentifierRandom`), [ADR-0133](ADR-0133-how-surl-http-answers-range-and-stores-put-uploads.md) (`PUT`
  under `--allow-uploads`), [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store
  is an `ISurlStore`), [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) (routes),
  [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) and
  [ADR-0211](ADR-0211-the-oauth-2-0-and-openid-connect-provider.md) (the model for shape and for a feature's own store).
- **Amends:** ADR-0002 decision 3's table (one row and one reference; see decision 1).
- **Acted on by:** BL-2651 (multistatus answer), BL-2652 (dispatch and `PROPFIND` and `OPTIONS` over three HTTP versions),
  BL-2653 (`--webdav`), BL-2654 (`Surl.Api`, `surl-mcp`), BL-2655 (`--aihelp`), BL-2656 (upstream curl pin), BL-2657
  (`MKCOL`, `PUT`, `DELETE`), BL-2658 (`COPY`, `MOVE`), BL-2659 (`PROPPATCH`, dead properties), BL-2660 (`LOCK`, `UNLOCK`),
  BL-2661 (`--aihelp` for writes), BL-2662 (upstream curl pin for writes), and one task this ADR files (the `webdav` store).
- **Oracle:** the specification, kind A under ADR-0210: RFC 4918 (HTTP Extensions for Web Distributed Authoring and
  Versioning). Section numbers read on 2026-12-11: 5 collections, 6 locking, 7 write lock, 8 general request and response
  handling, 9.1 `PROPFIND` (9.1.1 to 9.1.5 and the finite-depth precondition), 9.2 `PROPPATCH`, 9.3 `MKCOL`, 9.4 `GET` on
  collections, 9.6 `DELETE`, 9.7 `PUT`, 9.8 `COPY`, 9.9 `MOVE`, 9.10 `LOCK`, 9.11 `UNLOCK`, 10.1 `DAV`, 10.2 `Depth`,
  10.3 `Destination`, 10.4 `If`, 10.5 `Lock-Token`, 10.6 `Overwrite`, 10.7 `Timeout`, 11 status codes (207, 422, 423, 424,
  507), 13 multistatus, 14 XML elements, 15 live properties, 16 the DAV compliance classes. Pinned upstream curl 8.21.0's
  `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--webdav-*`
  option; those two are the Curl port's and are named in prose only. Upstream curl can still send every WebDAV request with
  `-X <METHOD>`, `-H`, `--data-binary` and `-T`, so the requests are measured with `Record-CurlExchange.ps1` before any byte
  is pinned (decision 11). This ADR pins no byte `surl` sends beyond what RFC 4918 fixes. The Curl port is never a client
  (ADR-0210 decision 2, kind A).

## Context

The book's `webdav-tools-list-and-sync-a-collection` recipe, with its C# and agent twins, and its "Protocols to Come" entry
(score 7.60) want a WebDAV collection to list, then to sync both ways, and later CalDAV and CardDAV on top (both are WebDAV
with extra methods and properties). Today `PROPFIND` is answered `501`, and the recipe uses a Python `dav-server.py`.
Read from source on 2026-12-11:

- `HttpRequestAnswerer` (`Surl.Protocol.Http.UnitLibrary`) is the one place that decides an answer for HTTP/1.x, HTTP/2 and
  HTTP/3 (ADR-0081 decision 8). Its order is: the login (`IHttpAuthenticationSession.JudgeAsync`), a fault rule's chosen error
  and the upload limit, the routes (`AnswerScriptedAsync`, ADR-0201), then `GET` and `HEAD` from the content store, `PUT`
  when `ContentExposureOptions.AllowUploads`, and otherwise `405` with `Allow` for the methods in `MethodsRefusedWithAllow`
  (`POST`, `PUT`, `DELETE`, `CONNECT`, `OPTIONS`, `TRACE`, `PATCH`) and `501` for any other, `PROPFIND` and the rest of
  RFC 4918's methods included. A fault `out-of-space` already answers `507 Insufficient Storage` on `PUT` (`WasRefusedAsOutOfSpace`).
- The content store (`Surl.Content`'s `ContentStore`) is the one store FTP, SFTP, SMB and the HTTP server share. It maps a
  request path with confinement (`MapRequestPathForCaller`), lists a folder (`ListDirectory`), opens an upload session
  (`OpenUploadAsync`, committed or disposed), and has `DeleteFile`, `RenameEntry`, `CreateDirectory` and
  `RemoveEmptyDirectory`. Every change is published as a `StoreChangedEvent` of `StoreKind.Content` (`Written`, `Deleted`,
  `Created`, `Renamed`), and the store resets, snapshots and restores. It has no recursive delete and no copy of a folder.
- A served file's `ETag` is a private static `ETagOf(ContentFileStatus)` in the answerer: the strong tag
  `"<modification ticks in hex>-<length in hex>"`. `PUT` already answers `ETag` of the stored file and honours `If-Match`,
  `If-None-Match` and `If-Unmodified-Since` (ADR-0184 decision 7).
- `IIdentifierRandom` is the instance's seedable source for identifiers that are not secrets (`--random-seed`; ADR-0124
  decision 6 keeps keys and nonces off it). `TimeProvider` is injected everywhere.
- `ISurlStore` keyed by a `StoreName` is the open extension point (ADR-0200); a store describes its operations as data and all
  three hosts and `--seed` serve them generically. `StoreChangedEvent` takes any `StoreName` and a custom change name.

## Decision

### 1. Placement (kind A, one horizontal library)

- `Protocols/Http/Surl.WebDav.UnitLibrary` and `.UnitTests` (BL-2651 onward). It holds: the `PROPFIND` and `PROPPATCH` body
  readers and the `207 Multi-Status` writer (`System.Xml`, `XmlReader` and `XmlWriter` only, no reflection serializer, so it
  is native AOT-safe), one class per method answer, the `If`, `Depth`, `Destination`, `Overwrite` and `Timeout` readers, and
  `WebDavState` (decision 6). It has no socket, no `HttpRequest` and no `HttpAnswer`: it takes a small `WebDavRequest`
  (method, decoded path, the few fields it reads, the body bytes, the caller) and returns a `WebDavAnswer` (status code,
  fields, body bytes). The HTTP server maps both ways, so the library never learns which HTTP version carried the request.
- References: `Surl.Protocol.Abstractions.UnitLibrary` (events, `ContentCaller`'s inputs, `IIdentifierRandom`, the fault
  plan) and `Surl.Content.UnitLibrary` (the store). Nothing else. `Surl.Protocol.Http.UnitLibrary` may reference it. No other
  protocol server does, so CalDAV and CardDAV, when they come, are new horizontal libraries beside it that reference it
  (a later ADR). It never references a protocol server.
- ADR-0002 decision 3's table gains the row `Surl.WebDav.UnitLibrary (ADR-0213)` and `Surl.Protocol.Http.UnitLibrary` may
  reference it. BL-2651 adds the `ProtocolIsolationTests` row and BL-2652 the HTTP server's reference.
- The library is a kind A horizontal library, not an extended server, has no scheme, and is not touched by
  `SURL_EXTENSIONS=0` (ADR-0210 decision 4).

### 2. How `HttpRequestAnswerer` hands it the methods

- The answerer gains one optional collaborator, a `WebDavService` of the library (null when `--webdav` is not given). Every
  HTTP version builds it the same way, from the same composition (BL-2652 builds it once; BL-2657 to BL-2660 change only
  `Surl.WebDav`).
- Order, extending ADR-0201's: login, fault rule and upload limit, routes, **WebDAV**, then the content store. A `--route`
  therefore overrides a WebDAV method for its path, as it overrides a file. A request the login refuses never reaches WebDAV.
- The methods WebDAV owns are `OPTIONS`, `PROPFIND`, `PROPPATCH`, `MKCOL`, `DELETE`, `COPY`, `MOVE`, `LOCK` and `UNLOCK`.
  `GET` and `HEAD` stay in the answerer (RFC 4918 section 9.4: a `GET` on a collection is as the server does it today, the
  listing the `--list-directories` switch decides or `404`). `PUT` stays in the answerer's `AnswerPutAsync`, so it keeps its
  upload session, upload limit, preconditions and `ETag` answer unchanged; WebDAV adds two hooks to it, the lock check
  (BL-2660) and the `409` for a missing parent, which `UploadNotOpened` already gives (section 9.7.1).
- The methods RFC 4918 defines that are not built yet are answered `501 Not Implemented` while `--webdav` is on, with a fixed
  text and without an `Allow` field naming them; each task that builds one removes it from that list. With `--webdav` off
  every method is answered exactly as today: `PROPFIND`, `PROPPATCH`, `MKCOL`, `COPY`, `MOVE`, `LOCK` and `UNLOCK` are `501`
  (not in the answerer's `MethodsRefusedWithAllow` list), and `OPTIONS` and `DELETE` are `405` with the same `Allow`;
  BL-2652's test pins it.
- `OPTIONS` (section 10.1 and 18): `200` with `Content-Length: 0`, `Allow` listing the methods built and permitted, and `DAV`.
  Without `--allow-uploads`: `DAV: 1` and `Allow: OPTIONS, GET, HEAD, PROPFIND`. With it, and once `LOCK` is built:
  `DAV: 1, 2` and `Allow: OPTIONS, GET, HEAD, PUT, DELETE, MKCOL, COPY, MOVE, PROPFIND, PROPPATCH, LOCK, UNLOCK` (the
  methods built so far). `DAV: 3` is not claimed: class 3 is RFC 4918's own revision marker and the library does not claim
  every clause of it (ADR-0210's "faithful mate" rule applies: claim what is built).
- Every other `405` the answerer writes while `--webdav` is on carries the same `Allow` as `OPTIONS` would.

### 3. The opt-in option and what writes need

- `--webdav`, a flag with no argument, in the categories `http`, `testing` and `security`, and a `-K` file line `webdav`. It is
  not negatable (nothing else in the group is), and given twice is the same as once. It is accepted on any listen URL and
  takes effect on `http` and `https` listeners, over HTTP/1.1, HTTP/2 and HTTP/3, as `--add-header` does; on another scheme
  it has no effect.
- Off by default; a default run is byte for byte today's behaviour.
- **Reads** (`OPTIONS`, `PROPFIND`) need what `GET` needs: the login rule of FR-014 (anonymous reads on a scheme that has never
  had an account, a login once it has had one), the share's read access, and path confinement.
- **A `PROPFIND` of `Depth: 1` lists a folder's members whatever `--list-directories` says**, because naming `--webdav` is
  the explicit ask to list; `GET` of the same folder still follows the switch. That widens what a peer may see, so the
  option is a loosening that warns: when `--webdav` is given without `--list-directories`, it writes the constant line
  `warning: --webdav lists folders to PROPFIND although --list-directories is not given` on standard error on every start
  (FR-029's rule). Hidden entries, dot files without `--serve-dot-files` and the entries the share refuses are left out as a
  `GET` would refuse them (`ContentStore.ListDirectoryWhateverTheListingSwitchSays` is the call).
- **Writes** (`PUT` as today, and `MKCOL`, `DELETE`, `COPY`, `MOVE`, `PROPPATCH`, `LOCK`, `UNLOCK`) need **both** `--webdav`
  (for the new methods) **and** `--allow-uploads`, **and** a login unless `--allow-anonymous`, exactly the rule `PUT` has
  today (FR-014: "for every write, a request needs a login unless `--allow-anonymous`"). There is no new write option:
  `--allow-uploads` stays the one switch for writing over HTTP, FTP and the rest, so a test that already writes needs
  nothing more but `--webdav`. A write method without `--allow-uploads` is `405` with the read-only `Allow`, as `PUT` is.
  The authentication session classifies every method but `GET`, `HEAD`, `OPTIONS` and `PROPFIND` as a write (BL-2652 tests
  it, because the session today knows only `PUT`). A share's access (ADR-0102) and a read-only file (ADR-0198) are honoured
  as `PUT` honours them: `403`.
- **Confinement.** Every request path and every `Destination` goes through `MapRequestPathForCaller`, so `..`, a share the
  caller may not read or write, and a path outside the root are refused as `GET` and `PUT` refuse them; no WebDAV method
  touches the file system except through `ContentStore`. A `Destination` is an absolute URI or an absolute path; its path
  is percent-decoded once and mapped the same way. A `Destination` whose authority is not the request's `Host` is `502 Bad
  Gateway` (section 9.8.5), never followed.

### 4. Read-only behaviour (BL-2651, BL-2652)

- **Request.** The body is `propfind` with `allprop`, `propname` or `prop`, or empty (taken as `allprop`, section 9.1). It is
  read through an `XmlReader` with `DtdProcessing.Prohibit`, `XmlResolver = null` and `MaxCharactersInDocument` of 1 MiB; a
  body that is not well formed, has a DTD, is not a `propfind` in `DAV:`, or holds none of the three choices is `400 Bad
  Request` with a fixed text and no exception text (NFR-019); a body over 1 MiB is `413`. No external entity is ever resolved.
- **`Depth`** (section 10.2 and 9.1): `0` the resource alone, `1` it and its direct members, and `infinity` or no `Depth` field
  at all is refused `403 Forbidden` with `Content-Type: application/xml; charset=utf-8` and the body
  `<?xml version="1.0" encoding="utf-8"?><D:error xmlns:D="DAV:"><D:propfind-finite-depth/></D:error>` (the precondition
  element section 9.1 names; an absent `Depth` is `infinity`, so a client that sends none is told why). Any other value is
  `400`. No tree walk is ever done for a `PROPFIND`, so the answer size is bounded by one folder: at most 10,000 members
  (more is `507` for the response, as section 9.1 allows a server to refuse), each with at most the properties below.
- **Answer.** `207 Multi-Status`, `Content-Type: application/xml; charset=utf-8`, an exact `Content-Length`, a UTF-8 body without
  a byte order mark: one `D:response` per resource, in order resource first then members in ordinal order of name, each with
  `D:href` and `D:propstat` groups. A requested property that is not known is in a `404 Not Found` propstat (section 9.1.3);
  `propname` lists names with empty values (section 9.1.4); `allprop` lists every live property the resource has, then its dead
  properties (decision 6), and not `supportedlock`/`lockdiscovery` until BL-2660 builds them (RFC 4918 section 9.1: allprop
  need not include every property). The prefix is `D` for `DAV:`; a dead property keeps its own namespace.
- **`D:href`.** The request's path form: absolute path, each segment percent-encoded per RFC 3986 (unreserved kept, space
  `%20`), a collection's href ending in `/`, the root `/`. A `PROPFIND` at `/a` of a folder is answered with `/a/` as the href
  (RFC 4918 section 5.2 permits and prefers it; a `Content-Location` field is not sent).
- **Live properties served** (section 15): `resourcetype` (`<D:collection/>` for a folder, empty for a file),
  `getcontentlength` (files only), `getlastmodified` (files and folders; the RFC 9110 `IMF-fixdate`, the same text `GET`'s
  `Last-Modified` has, at second precision), `getetag` (files only; decision below), `displayname` (the decoded last segment;
  empty for the root), `getcontenttype` (files only; the same media type `GET` answers, from `ContentMediaTypes`), and, with
  BL-2660, `supportedlock` and `lockdiscovery`. `creationdate`, `getcontentlanguage` and the quota properties (RFC 4331) are
  not served: asked by name they are in the `404` propstat. A folder has no `getcontentlength`, `getetag` or
  `getcontenttype`.
- **The ETag rule, shared with `GET`'s.** `getetag` is the same strong tag `GET`, `HEAD` and `PUT` answer
  (`"<ticks in hex>-<length in hex>"`), so a client's `If-Match` taken from a `PROPFIND` works on `PUT`. The tag's formatter
  moves from the answerer's private `ETagOf` into `Surl.Content` (BL-2651; `ContentFileStatus` gains the one method), so
  `Surl.WebDav` and the answerer cannot disagree and there is one place to change it. A folder has no tag.
- A path that maps to nothing is `404`, a path the share refuses is `404` as `GET` answers it, and a body that is not
  readable (unannounced framing) is `400` as `PUT` answers it.
- `PROPFIND` is read-only and publishes nothing but the exchange and, for a dead-property read, nothing at all.

### 5. Writes (BL-2657 to BL-2659)

Each takes the login, `--allow-uploads` and confinement of decision 3, and each goes through `ContentStore` only, so FTP,
SFTP, SMB, `put_file` and `read_file` see a WebDAV write at once and a write over those is seen by the next `PROPFIND`.

- **`MKCOL`** (9.3): `CreateDirectory`; `201 Created` with `Content-Length: 0`; `405` when the path exists; `409` when its
  parent is missing; `415` when it has a request body; `403` when the store refuses.
- **`DELETE`** (9.6): a file is `DeleteFile`; a folder is removed members first, then `RemoveEmptyDirectory`, by a loop in
  `Surl.WebDav` (the store has no recursive delete, and one is not added, since FTP's `RMD` must keep refusing a full
  folder). `204 No Content` when all went; when a member cannot be removed (read-only, refused) the answer is `207` naming
  each failed member with its status and every ancestor `424 Failed Dependency` omitted as section 9.6.1 says (the parent is
  not removed and is not listed). A `Depth` other than `infinity` on a collection is `400`. A missing path is `404`.
- **`PUT`** (9.7): unchanged (ADR-0133, ADR-0184): `201` for a new file, `204` for a replaced one, `409` for a missing parent,
  `412` for a failed condition, `413` past `--max-upload-bytes`, `507` with an `out-of-space` fault, `403` for a read-only
  file. WebDAV adds the lock check (decision 7) and nothing else; the answer to a `PUT` is the same with `--webdav` off but
  `--allow-uploads` on.
- **`COPY` and `MOVE`** (9.8, 9.9): `Destination` is required (`400` without it), `Overwrite` is `T` (default) or `F`; `Depth`
  is `0` or `infinity` for `COPY` (`infinity` default; a folder copied at `0` becomes an empty folder, section 9.8.3) and
  is `infinity` only for `MOVE`. `201` over a missing destination, `204` over an existing one with `Overwrite: T`, `412` over
  an existing one with `Overwrite: F`, `409` when the destination's parent is missing, `403` when source and destination are
  the same resource or one is inside the other, `502` for a destination on another authority, and `207` for a folder where
  some members failed (each named). A file is copied by `CopyFileBytesAsync` into an upload session, a folder by walking it,
  and `MOVE` is `RenameEntry` when the store can rename (same share) and copy then delete otherwise. A destination that is
  overwritten is first deleted as `DELETE` does. Dead properties copy and move with the resource (decision 6), live
  properties are recomputed. `MOVE` of a lock-owning resource is as decision 7.
- **`PROPPATCH`** (9.2): the body is `propertyupdate` with `set` and `remove` in order; a dead property is an element in any
  namespace other than `DAV:`; a live property (`DAV:` names, or any named in decision 4) is `403 Forbidden` with the
  `cannot-modify-protected-property` precondition. All or nothing: when any instruction fails, every other one is `424 Failed
  Dependency` and nothing changes, answered `207` (section 9.2.1). A `remove` of a property not there succeeds. `PROPPATCH` of
  a missing path is `404`.
- **Content type of every error body** is the fixed text the answerer already writes for that status (no new body), except
  `207` and the preconditions above, which are XML.
- **Faults.** `delay`, `drop` and `error` with `path=` apply to a WebDAV method as to any request, before it reaches WebDAV
  (they already run before the routes); `refuse-login` applies to the login; `out-of-space` makes `PUT`, a `COPY` or `MOVE`
  that needs bytes, and a `LOCK` that creates an empty file answer `507 Insufficient Storage` (section 11.5), the content
  store's existing mechanism. A `COPY` or `MOVE` of a folder that runs out of space part way is `207` with `507` for the
  members that did not fit. No new fault kind.
- **Events.** A write publishes the content store's own `StoreChangedEvent`s with the exchange's id (`Created` for a folder,
  `Written` for a file, `Deleted`, `Renamed` with `PreviousName` for a `MOVE` that renames), because the store publishes them;
  `Surl.WebDav` publishes no content event of its own. It publishes a `StoreChangedEvent` of store `webdav` only when its own
  state changes (decision 6).

### 6. Where dead properties and locks live

- **The state is a store of its own, named `webdav`**, on `Surl.Composition.Stores` (ADR-0200), with its state in
  `Surl.WebDav`'s `WebDavState` (no static state: one `WebDavState` per instance, held by the store and handed to the
  `WebDavService`). It is registered only when `--webdav` is given, so a default run composes nothing new. Dead properties and
  locks both live in it, because a lock and a property are both a fact about a path that the content store (which is bytes
  and names) does not hold, and one store resets, snapshots and restores them together.
- **Dead properties.** Keyed by the resource's absolute path (its mapped request path, case as the store has it): an ordered
  map from (namespace, local name) to the serialized property element. Limits: 64 properties per resource, 8192 bytes per
  value (the figure `ObjectMetadataIndex` uses), 10,000 properties in all; past one the `PROPPATCH` instruction is `507` in
  its propstat. A `PROPFIND` reads them for a resource that exists (a property of a path that no longer exists is not shown).
- **Following the resource.** `MOVE` and `COPY` carry the properties; `DELETE` drops them. Because another protocol can
  delete or rename a file behind WebDAV's back, the store subscribes to the instance's event stream (ADR-0124: recording and
  hooks subscribe to the one stream rather than wiring their own) and, on a content `Deleted` or `Renamed` event, drops or
  moves the properties and drops the locks of that path and of every path under it. The WebDAV methods update the state
  themselves, synchronously, in the same call; the subscription covers the other protocols and is idempotent.
- **Reset, snapshot, restore.** Reset empties both properties and locks (no lock survives a reset, so a test never inherits a
  lock). A snapshot holds both, with each lock's expiry as an absolute instant of the injected `TimeProvider`, and a restore
  puts them back into the instance that took it, then drops any lock already past its expiry. They are in a snapshot's byte
  count and follow ADR-0195's choice of stores (`webdav` is a store name). The store is not on disk even with `--directory`
  (in memory; the folder's content store may be on disk), so it never blocks a reset as a disk-backed content store does.
- **Operations** (data, served by every host, ADR-0200): `set_property` (`path`, `namespace`, `name`, `value`, so a test
  seeds a dead property before it starts, through `--seed webdav:set_property;path=/a.txt;namespace=urn:t;name=tag;value=x`),
  `list_properties` (`path`), `list_locks`, `release_lock` (`token`; frees a stuck lock without waiting for its timeout) and
  `clear`. Reads publish nothing and consult no fault (ADR-0164).
- **Events of this store.** `StoreChangedEvent` for store `webdav`, change `Written` for a property or lock set or refreshed,
  `Deleted` for one removed or expired-and-removed, `Seeded`, `Reset`, `Restored`, with `Name` the resource path. A lock
  token is not in an event beyond the exchange bytes ADR-0182 already bounds; a property value is not in an event.
- A task is filed for the store (decision 11) because BL-2659 and BL-2660 both need it and neither owns the registration.

### 7. Locks (BL-2660)

- **Token and clock.** A token is `urn:uuid:` followed by a version 4 UUID built from 16 bytes of `IIdentifierRandom`
  (ADR-0124 decision 6: a lock token is an identifier, not a secret, since a write needs a login anyway; `--random-seed`
  makes it repeatable and no new seed option is added). A lock's expiry and refresh are decided on the injected
  `TimeProvider`; an expired lock is dropped when next looked at and by a sweep on each WebDAV write. `Timeout: Second-N` is
  honoured up to a ceiling of 3600 seconds; `Infinite`, none, or a larger value gets a granted `Second-<n>` of 600 (default)
  or the ceiling, and the answer states the timeout granted.
- **Kinds.** Write locks only (section 7): exclusive and shared, `Depth` `0` or `infinity`. `supportedlock` says so. A `LOCK`
  of a missing path creates an empty file (section 9.10.4, `201`) and so needs `--allow-uploads`, a login and may meet
  `out-of-space`. A second exclusive `LOCK`, or any `LOCK` against an exclusive one, is `423 Locked` (answered as section
  9.10.6's `207` for a descendant conflict, or `423` for the resource). A `LOCK` with no body and an `If` header refreshes the
  lock named (section 9.10.2) and resets its timeout from now.
- **The check.** A `PUT`, `DELETE`, `MKCOL`, `PROPPATCH`, `COPY` (destination), `MOVE` (source and destination) or a `LOCK`
  of a locked resource (or of a descendant of a depth-infinity lock, and creating a member of a locked collection) is `423
  Locked` unless the request's `If` header (section 10.4) carries the lock's token in a matching list and, when the list
  names an entity tag, the resource's current ETag. `If` is read in full (tagged and untagged lists, `Not`, state tokens and
  entity tags); a malformed `If` is `400`. `UNLOCK` (9.11) takes `Lock-Token`, answers `204`, and is `409` when the token is
  not a lock on the resource and `403` when the lock belongs to another account (the account is recorded with the lock).
  `LOCK` answers `200` with `Lock-Token: <urn:uuid:...>` and a `prop` body whose `lockdiscovery` has the `activelock`
  (section 9.10.1, with `owner` echoed verbatim, at most 1024 bytes).
- **Reach.** Locks bind WebDAV writes only. An FTP, SFTP or SMB write ignores them (those protocols have their own locks or
  none), and a `GET` is never refused for a lock. Listed under Consequences. A `DELETE` or `MOVE` of a locked resource
  removes its locks as it removes the resource.

### 8. Stand-in contract (ADR-0210 decision 6)

1. **Store.** Files and folders are the shared content store, so a file put over WebDAV is an `ftp://`, `sftp://`, `smb://`
   and HTTP `GET` target and the reverse; dead properties and locks are the new `webdav` store (decision 6). No mail, message
   or account state.
2. **Events.** Each exchange is the HTTP server's normal exchange; each content change is the content store's
   `StoreChangedEvent`; the `webdav` store's changes are `StoreChangedEvent` of store `webdav`. No new event kind is needed,
   so ADR-0171 is not triggered. A `PROPFIND` and an `OPTIONS` publish only the exchange.
3. **Seed, reset, snapshot.** Files by `--seed`, `Seeds` and `put_file`; dead properties by `webdav:set_property`; reset and
   snapshot as decision 6; with `--directory` the content store refuses them as ADR-0124 decides, and the `webdav` store
   still takes them when named (ADR-0195).
4. **Faults.** As decision 5: `delay`, `drop`, `error`, `refuse-login`, `out-of-space` apply; a lock cannot be made to expire
   by a fault rule, a test advances the injected clock (in process) or uses a short `Timeout: Second-1` (over a host).
5. **Time and randomness.** Lock timeouts on `TimeProvider`, lock tokens from `IIdentifierRandom`; `getlastmodified` is the
   file's, as `GET`'s is.

### 9. The three hosts and `--aihelp`

- `surl`: `--webdav` (decision 3), its `OptionArgumentType` (none; a flag), its `OptionHelp`, categories `http`, `testing`
  and `security`, a `-K` line `webdav`. No other new option: writes use the existing `--allow-uploads`, `--allow-anonymous`,
  `--user`, `--list-directories`, `--max-upload-bytes` and `--fault`. `--webdav` with no HTTP listen URL is accepted and
  ignored.
- `Surl.Api`: `SurlServerOptions.WebDav`, a `bool`, added and never repurposed; `AllowUploads` is the existing member. A
  test reads and seeds the `webdav` store through `DescribeStores` and `RunStoreOperationAsync`.
- `surl-mcp`: `start_server`'s `arguments` takes `--webdav` as any option; `list_store_operations` and `run_store_operation`
  serve the `webdav` store's operations with no new tool. A folder is listed with a `PROPFIND` through a client; the
  `get_exchanges` tool shows each WebDAV exchange. `StartServerSafetyCheck` needs no change (nothing here opens a connection
  out).
- `--aihelp`: no new topic (WebDAV is not a scheme): the `http` topic gains the prose and one example for the read-only
  methods (BL-2655) and later the writes and locks (BL-2661), and `testing` names the `webdav` store's operations. The
  example's curl line is upstream curl's `curl -X PROPFIND -H "Depth: 1" http://127.0.0.1:<port>/` (and, for writes,
  `curl -X MKCOL`, `curl -T`, `curl -X MOVE -H "Destination: ..."`); the Curl port's `--webdav-list` and `--webdav-sync` are
  named in prose only (ADR-0083 decision 8). No new `SurlExitCode`.

### 10. Determinism and security

- The same requests on the same state give the same bytes: members in ordinal order, tokens from the seedable source,
  timeouts on the injected clock, and `getlastmodified` from the file.
- XML hardening: no DTD, no external entity, the 1 MiB body cap, a depth cap of 64 elements and a cap of 1,000 `prop`
  elements in one request. A `PROPFIND`'s answer is bounded by one folder (decision 4).
- No exception text, file-system path or Windows-only error text in an answer or an event (NFR-019); no secret is stored: a
  lock records the account name, never a password.
- A write widens what a peer may do, so it is off until `--allow-uploads` and `--webdav` both ask for it, and needs a login.
  The only unconditional loosening is the listing in decision 3, and it warns.

### 11. What this means for the chain (each logged in the task)

- **BL-2651**: places `Surl.WebDav` (references `Surl.Protocol.Abstractions` and `Surl.Content` only), moves the ETag formatter
  into `Surl.Content`, builds the `PROPFIND` reader and multistatus writer with decision 4's limits, and takes `Depth` `0` and
  `1`; the refusal of `infinity` is built here and wired by BL-2652.
- **BL-2652**: builds `WebDavService`'s dispatch once, with every defined method not yet built `501`, `OPTIONS` with `DAV` and
  `Allow`, the `Allow` on `405`, the write classification of every method but `GET`, `HEAD`, `OPTIONS` and `PROPFIND` in the
  authentication session, and the `--webdav`-off test.
- **BL-2653**: `--webdav`, with its warning when `--list-directories` is absent.
- **BL-2654**: `SurlServerOptions.WebDav` and `start_server`'s `--webdav` argument.
- **BL-2655**: prose in the `http` topic; the example runs `--webdav`, `--list-directories` is not needed in it.
- **BL-2656**: adds the missing-`Depth` and `OPTIONS` cases to its four.
- **BL-2657 to BL-2658**: decision 5, with `Surl.WebDav`'s recursive `DELETE` and `COPY`.
- **BL-2659 and BL-2660** keep their state in `WebDavState`; the `webdav` store's registration is the one task this ADR files:
  "Register the `webdav` store with its operations, reset, snapshot and event subscription" (depends on BL-2659 and BL-2660;
  BL-2661 and BL-2662 depend on it).
- **BL-2661, BL-2662**: prose and pins as decisions 5 and 7 read.

## Consequences

Good:
- One library carries WebDAV for one folder, shared with FTP, SFTP and SMB through the one content store, so the book's
  list-and-sync recipe, in .NET and for an agent, needs no Python and no glue.
- CalDAV and CardDAV later add libraries beside `Surl.WebDav` that reuse its multistatus writer, `If` and lock machinery.
- Nothing is added to a default run; writes need three explicit things (`--webdav`, `--allow-uploads`, a login).

Costs and caveats:
- Locks bind WebDAV writes only; an FTP or SFTP write ignores them. A stand-in for a client that expects a lock to block
  every writer needs a fault rule or the WebDAV path for all writers.
- Dead properties and locks are in memory only, even with `--directory`, and are not in a content snapshot taken by a host
  that names `content` alone.
- Dead properties follow a resource only through WebDAV and the event subscription; a file replaced by another protocol keeps
  them (`PUT` replacing keeps them as a `PUT` replacing a resource does in RFC 4918's model).
- `PROPFIND` with `Depth: infinity` is refused, as RFC 4918 allows (section 9.1); a client that always sends it gets the
  `propfind-finite-depth` precondition. No `Depth: infinity` mode exists.
- `getcreationdate`, quota properties, the `DAV: 3` claim, `ACL`, `SEARCH`, `REPORT` and versioning are not built (CalDAV's
  `REPORT` comes with its own ADR).
- `--webdav` lists folders `--list-directories` would hide, and says so on standard error.

## Alternatives considered

- **Put WebDAV in `Surl.Protocol.Http.UnitLibrary`.** Rejected: ADR-0210 decision 3 sends a piece with its own format and state
  machine to a library beside the server, and CalDAV and CardDAV will reuse it.
- **A WebDAV extended server on its own scheme (`dav://`).** Rejected: WebDAV is `http` and `https`, an original server's
  answers (kind A); an extended scheme would make `SURL_EXTENSIONS=0` turn it off, which ADR-0210 decision 4 forbids.
- **A decorator as ADR-0211's `OpenIdProviderHandler`.** Rejected here: a WebDAV write must meet the login, the fault rules, the
  routes, the upload limit and the content store's session in `HttpRequestAnswerer`'s order, and `PUT` stays in the answerer.
  A decorator outside it would run before the login or duplicate it.
- **A new write option (`--webdav-write`).** Rejected: `--allow-uploads` is already the one switch and a test that writes
  over FTP expects it to cover WebDAV too.
- **Keep dead properties and locks in the content store's `ObjectMetadataIndex`.** Rejected: that index is for object-store
  metadata keyed by bucket and key, has no lock notion and no clock, and is on disk with `--directory`; mixing would break the
  content store's snapshot contract.
- **Serve `Depth: infinity`.** Rejected: RFC 4918 section 9.1 lets a server refuse it with `propfind-finite-depth`, and a
  walk of a whole tree on a stand-in is an unbounded answer.
- **Lock tokens from `RandomNumberGenerator` or a new `--webdav-seed`.** Rejected: a token is an identifier, `--random-seed`
  is the project's one repeatable-identifier switch (ADR-0124 decision 6), and a write needs a login anyway.
- **A cooperative lock that also stops FTP and SFTP writers.** Rejected: it would make the content store lock-aware and
  change every protocol server's write path; a later ADR can add it.
- **Let the Curl port's `--webdav-list` and `--webdav-sync` be `Integration` clients.** Rejected: ADR-0210 decision 2, kind A.
