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
- `WebDavRequest`, `WebDavAnswer` - public. No `HttpRequest`, no `HttpAnswer`, no socket: the library never learns
  which HTTP version carried the request.
- `PropfindBodyReader`, `WebDavDepthField`, `WebDavHref`, `WebDavResource`, `MultistatusWriter`, `WebDavNames` -
  internal, visible to `Surl.WebDav.UnitTests` only.

`System.Xml` only: `XmlReader` with `DtdProcessing.Prohibit` and no resolver, at most 1 MiB of body, 64 levels of
elements and 1,000 `prop` children, and `XDocument` written through an `XmlWriter`, so it is native AOT-safe. No DTD
and no external entity is ever read; no exception text is ever in an answer.

References `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Content.UnitLibrary` only (ADR-0213 decision 1);
never a protocol server. `getetag` is `ContentFileStatus.StrongETag()`, the tag `GET` answers.
