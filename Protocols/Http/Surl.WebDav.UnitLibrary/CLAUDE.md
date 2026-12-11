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
  dead properties after the live ones, `DELETE` drops them with the resource. Registering it as the `webdav` store is
  BL-2786; locks join it in BL-2660; `COPY` and `MOVE` carrying properties is BL-2658.
- `WebDavRequest`, `WebDavAnswer`, `DeadPropertyInstruction` - public. No `HttpRequest`, no `HttpAnswer`, no socket: the library never learns
  which HTTP version carried the request.
- `PropfindBodyReader`, `WebDavDepthField`, `WebDavHref`, `WebDavResource`, `MultistatusWriter`, `WebDavNames` -
  internal, visible to `Surl.WebDav.UnitTests` only.

`System.Xml` only: `XmlReader` with `DtdProcessing.Prohibit` and no resolver, at most 1 MiB of body, 64 levels of
elements and 1,000 `prop` children, and `XDocument` written through an `XmlWriter`, so it is native AOT-safe. No DTD
and no external entity is ever read; no exception text is ever in an answer.

References `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Content.UnitLibrary` only (ADR-0213 decision 1);
never a protocol server. `getetag` is `ContentFileStatus.StrongETag()`, the tag `GET` answers.
