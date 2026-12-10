# Surl.Extended.Protocol.OciRegistry.UnitLibrary

The `oci` server (ADR-0115): answers OCI Distribution Specification v1.1.0 registry requests over
HTTP/1.1 on the shared `ContentStore`, where a repository `a/b` is the folder `a/b` holding an OCI
Image Layout - `oci-layout`, `blobs/<algorithm>/<hex>`, `index.json` (ADR-0100 decision 2.4). An
extended server (ADR-0083): judged by the distribution and image specifications, never by upstream
curl (which has no `oci`) and never by the Curl port. Namespace `Surl.Extended.Protocol.OciRegistry`.

Reads (BL-436, ADR-0115 decisions 1, 2, 3 and 5):

- `GET /v2/` - `200 {}`.
- Manifests (end-3), `GET` and `HEAD` by tag or digest: `Content-Type` the listing descriptor's
  media type without parameters, `Docker-Content-Digest`. `Accept` neither converts nor refuses.
  A digest names a manifest when `index.json` lists it or an image index it lists names it.
- Blobs (end-2), `GET` and `HEAD` by digest: `application/octet-stream`, `Docker-Content-Digest`,
  `Accept-Ranges: bytes`; one `Range` is `206`, an unsatisfiable one `416` with
  `Content-Range: bytes */<size>`, several ranges are ignored. A manifest's digest is no blob.
- The tag list (end-8): ordinal order, `n` (0 to 10000, else `400 UNSUPPORTED`), `last`, and a
  `Link: <...>; rel="next"` while tags remain. Tags off Dist's grammar in `index.json` are skipped.
- The referrers API (end-12): an image index of the manifests whose `subject.digest` is the digest,
  plus the entries of an image index tagged `<alg>-<hex>`, filtered by `artifactType` (with
  `OCI-Filters-Applied: artifactType`), ordered by digest; an invalid digest is `400 DIGEST_INVALID`.

Every file is served only after its bytes hash to the digest its name claims (`sha256` or `sha512`);
one that does not is `BLOB_UNKNOWN` or `MANIFEST_UNKNOWN` and noted. With an `ObjectMetadataIndex`
(the public constructor that takes one, as `S3ProtocolServer` does) the check runs once per file stamp
(length and last write time): a passed check is recorded with `RecordVerifiedDigestAsync` against the
status read before hashing, and `IsDigestVerifiedAsync` answers later reads, so a blob pulled twice is
read whole once to hash and once per serve (BL-865, ADR-0115 decision 2.1). A file changed through the
store gets a new stamp and is checked again. A repository whose first segment names a share the
caller may read (its files are in the share, outside the root the index keys) and a server built
without an index check on every read; under the name of a share the caller may not read, the files
are under `.surl/hidden-share-names`, keyed there by `ObjectMetadataKeyFor` and cached as under a
missing name (ADR-0194, ADR-0115 Amendment 4). Manifests are read up to 4 MiB and `index.json` up to 16 MiB; an `index.json` that does
not parse is read as empty and noted.

Every other request: a path no endpoint matches `404 UNSUPPORTED`; an endpoint's path with another
method `405 UNSUPPORTED` with `Allow`; a name off the grammar or past 255 bytes `400 NAME_INVALID`;
no repository `404 NAME_UNKNOWN`. Every answer carries `Date`, `Server: surl` and
`Docker-Distribution-API-Version: registry/2.0`; every error the one-line JSON body
`{"errors":[{"code":…,"message":…}]}` with Dist's description as the fixed message (none on `HEAD`).
A connection past a connection limit is `429 TOOMANYREQUESTS` (`OciRegistryProtocolServer` is the
`IConnectionRefusalWriter`).

Writes (BL-437, ADR-0115 decisions 3, 3.1 and 5.4, ADR-0130), each `403 DENIED` unless the store
allows uploads (`--allow-uploads`), and `403 DENIED` where the share forbids the write:

- Blob uploads: `POST .../blobs/uploads/` opens a session (`202`, `Location`, `Range: 0-0`,
  `Docker-Upload-UUID`); `PATCH` appends a chunk (`Content-Range` must start at the bytes held,
  else `416 BLOB_UPLOAD_INVALID`, and span the `Content-Length`, else `400 SIZE_INVALID`); `GET` is
  its status (`204`); `PUT ?digest=` closes it with an optional last chunk; `DELETE` cancels it. A
  single `POST ?digest=` uploads in one request; `?mount=&from=` copies a blob from a repository the
  caller may read (`201`), or opens a session (`202`). A digest the bytes do not hash to is
  `400 DIGEST_INVALID`; past `--max-filesize` `413 SIZE_INVALID`. Sessions (at most 1000, else
  `429`) expire after an idle hour on the `TimeProvider`: `404 BLOB_UPLOAD_UNKNOWN`. Bytes stage in
  a hidden content store upload file in `blobs/`, are committed to `blobs/oci-upload-<id>`, then are
  renamed to `blobs/<algorithm>/<hex>`; a refused rename, as over a read-only blob file, deletes the
  `oci-upload-<id>` file and is `403 DENIED`.
- Manifest pushes (`PUT .../manifests/<tag or digest>`): OCI or Docker schema 2 media types, the
  body checked, stored byte for byte and listed in `index.json` (tagged or untagged); missing
  blobs or manifests `400 MANIFEST_BLOB_UNKNOWN` once per digest; past 4 MiB `413 MANIFEST_INVALID`;
  a `subject` answered with `OCI-Subject`; 10000 descriptors `403 DENIED`, `repository is full`.
- Deletes: a manifest by digest (file and descriptors; a read-only file is `403 DENIED` and `index.json` is restored), a tag (its descriptor only), a blob
  (`202`).
- The first upload session or manifest push creates the repository (`oci-layout`, `blobs`);
  a file in the way, a name inside another repository's `blobs`, or a non-empty non-repository
  folder is `400 NAME_INVALID`; a share the caller may read whose own directory is missing is
  `404 NAME_UNKNOWN` and is never created; to a caller who may not read a share, a push under its
  name creates a repository as under a missing name (ADR-0194).

Write deadline of a size refusal (ADR-0006 section 5; BL-2180, BL-2197): every `413` past a size
bound is written within one second on the exchange's `TimeProvider` or given up on, with an
exchange-log note, and the connection then closes without an abort. One that leaves the request body
unread (a blob past `--max-filesize`, a manifest announced or chunked past a bound before it was
read whole) is an `HttpAnswer` refusal, which always closes the connection. The two that leave
nothing unread - a mount past `--max-filesize` with no request body, and a chunked manifest read
whole and then found past 4 MiB - are no refusal: they ask for the deadline
(`HttpAnswer.AsksForWriteDeadline`) and, written in time, keep the connection open when the request
lets it. `OciReply.Error` sets both from `OciError.IsPastSizeBound`.

Token authentication (BL-438, ADR-0115 decision 4 and Amendment 1):

- `GET /token?service=surl&scope=repository:<name>:<actions>` with `Authorization: Basic`, checked by
  `IAuthenticationPolicy.CheckPasswordLoginAsync`, answers `{"token","access_token","expires_in":300,"issued_at"}`.
  An account gets `pull`, plus `push` and `delete` under `--allow-uploads`; no credentials under
  `--allow-anonymous` (the policy's `AcceptedUnchecked`) gets an anonymous `pull`-only token. Unknown actions,
  other resource types, names off the grammar and scopes past 16 are dropped. Bad or missing credentials
  `401 UNAUTHORIZED` with `WWW-Authenticate: Basic realm="surl", charset="UTF-8"`; credentials the policy
  refuses over plain text `403 DENIED`; another `service` `400 UNSUPPORTED`; `POST` `405` with `Allow: GET`;
  10000 live tokens `429`. Tokens are 32 bytes from `RandomNumberGenerator`, base64url, kept in memory
  for 300 seconds on the `TimeProvider`. A token grants access, so `--random-seed` never decides it
  (ADR-0124 decision 6); the upload session UUID, which grants nothing, does follow
  `ExchangeContext.Identifiers` (ADR-0163). A test passes the internal constructor its own
  `RandomNumberGenerator` to know each token.
- Every `/v2/` request then needs `Authorization: Bearer <token>`: none `401 UNAUTHORIZED` with
  `Bearer realm="<http|https>://<host>:<port>/token",service="surl",scope="repository:<name>:<pull|pull,push|delete>"`
  (no scope on `/v2/`); an unknown or expired token or another scheme the same with `error="invalid_token"`; a
  token not granting the action `403 DENIED` with `error="insufficient_scope"`. Under `--allow-anonymous` a read
  with no `Authorization` is the anonymous caller; a write never is. The realm's host is the listen host when it
  is a DNS name, else the connection's local address - never `Host`. The order is endpoint, method, name, uploads
  off, token. A mount reads `from` only where the token grants `pull`.

An upload session answers only the account whose token opened it; another account's token gets
`404 BLOB_UPLOAD_UNKNOWN` (BL-891).

`surl` serves `oci` over TLS from the first byte (BL-1028): `oci` is in `TlsSchemes`, so a listen URL without `--cert` or `--self-signed` is `(58)`. `--oci-plaintext` (BL-971) serves it plain, its token realm `http`. A Bearer token over plain text is `403 DENIED` (`credentials over plain text are refused`) unless the policy allows plain-text secrets (`--allow-plaintext-auth` or `--allow-anonymous`); `OciAccessCheck` asks the policy with a probe password login, as `/token` does for Basic (BL-890, ADR-0115 Amendment 2).

- `OciRegistryProtocolServer` (public) - `IConnectionProtocolServer` over `Http1ConnectionServer`.
- `OciRequestAnswerer` - the `IHttpRequestHandler`: endpoint, method, name, repository, endpoint.
- `OciRequestTarget`, `OciEndpoint`, `OciQueryParameters`, `OciNames`, `OciDigest` - reading requests.
- `OciRepository`, `OciDescriptor`, `OciManifestJson`, `OciManifestFacts`, `OciFoundManifest`,
  `OciFoundBlob` - the layout.
- `OciPullAnswers`, `OciRangeSelection`, `OciTagsList`, `OciReferrers` - the answers.
- `OciWriteAnswerer`, `OciBlobUploads`, `OciManifestPush`, `OciDeletes` - the writes;
  `OciRepositoryCreation`, `OciPushedManifest`, `OciIndexFile` - what they check and write;
  `OciUploadSession`, `OciUploadSessions`, `OciUploadStream`, `OciServerState` - upload sessions and
  what one server keeps between requests; `OciRequestFields` - header fields.
- `OciReply`, `OciError`, `OciErrorBody` - common fields and error bodies.
- `OciTokenEndpoint`, `OciTokenBook`, `OciToken`, `OciTokenScope`, `OciActions` - issuing tokens;
  `OciAccessCheck`, `OciAccess`, `OciChallenge` - checking them and the `WWW-Authenticate` values.

This library references `Surl.Protocol.Abstractions`, `Surl.Content` and `Surl.HttpServing`, nothing
else (`ProtocolIsolationTests`), and never constructs a transport type. Tests replay request bytes
written from the specifications through `InMemoryConnection` on an `InMemoryContentFileSystem`.

Fault rules (BL-1189, ADR-0124 decisions 4 and 9): `OciRequestFaults` asks `ExchangeContext.Faults` at the command stage for each `/v2/` request once the token is accepted (account is the token's, `path` the request path without its query, `command` the method). `delay` holds it, `drop` aborts with no bytes, `error` answers `<status 400-599> <OCI error code>` with the specification's JSON error body. `/token` is not faulted: it is the server's login, not a registry operation.

Reset and accounts (BL-1232 and BL-2019, ADR-0167 decisions 2 and 4 and Amendment 3): `AbortOpenUploadsAsync` disposes every open upload session (a later request naming one is `404 BLOB_UPLOAD_UNKNOWN`; a session a request holds at that moment returns when the request ends) and `RevokeTokens` clears the token book (each earlier token is `401` with `error="invalid_token"`). `OciAccessCheck` also asks `IAuthenticationPolicy.HonoursTokenIssuedTo` on each use of an account's token: a token no longer honoured, such as a removed account's, is refused as unknown; the policy may honour a directory user's token although the account book does not name the user; an anonymous token is not checked.

- A blob upload whose commit an out-of-space fault rule refused (BL-2566, ADR-0129 amendment 3) is `503 UNAVAILABLE` (`OciError.Unavailable`) from `OciRepository.StoreBlobAsync`, not `403 DENIED`.
