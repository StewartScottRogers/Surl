# ADR-0221 — The HTTP server accepts resumable uploads: `--resumable-uploads`, tus 1.0 and the IETF draft at interop version 6

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2723, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13,
  recipe `resumable-upload-resume-a-broken-upload` and its C# and agent twins).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) (limits),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles, faults; decision 6),
  [ADR-0133](ADR-0133-how-surl-http-answers-range-and-stores-put-uploads.md) (how a `PUT` is stored),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (events),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store keyed by name),
  [ADR-0213](ADR-0213-the-webdav-server.md), [ADR-0220](ADR-0220-the-http-server-serves-a-server-sent-events-stream.md) and
  [ADR-0224](ADR-0224-the-privacy-pass-issuer-and-origin.md) (the model for shape).
- **Amends:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decision 4's `--fault` key table by one key,
  `after-received-bytes` (decision 9). ADR-0002 decision 3's table is not changed (decision 1).
- **Acted on by:** BL-2724 (tus), BL-2725 (draft), BL-2726 (option), BL-2727 (`Surl.Api`, `surl-mcp`), BL-2728 (`--aihelp`),
  BL-2729 (upstream curl pin), and the four tasks this ADR files (decision 13): BL-2813, BL-2814, BL-2815, BL-2816.
- **Oracle:** the specifications, kind A under ADR-0210.
  - **tus 1.0.0**, https://tus.io/protocols/resumable-upload, **read on 2026-12-11**: Core Protocol (`Upload-Offset`,
    `Upload-Length`, `Tus-Version`, `Tus-Resumable`, `Tus-Extension`, `Tus-Max-Size`; `HEAD` with `Cache-Control: no-store`;
    `PATCH` with `application/offset+octet-stream`, `409` on an offset mismatch, `204` with the new `Upload-Offset`; `OPTIONS`;
    an unsupported `Tus-Resumable` is `412` with `Tus-Version`), and the extensions Creation (`POST`, `201` with `Location`,
    `413` over the maximum, `Upload-Metadata`), Expiration (`Upload-Expires`, `404` or `410` after removal) and Termination
    (`DELETE`, `204`). The page has no section numbers; each rule is cited by its heading.
  - **The IETF draft `draft-ietf-httpbis-resumable-upload-05`**, https://datatracker.ietf.org/doc/html/draft-ietf-httpbis-resumable-upload-05,
    **read on 2026-12-11**. Its section "Draft Version Identification" (4.2) says "The current interop version is 6", so
    **interop version 6 is revision -05** (October 2024). Revision -06 says 7, and later revisions differ in places this ADR
    marks. Sections used: 4 upload creation, 4.1 feature detection, 4.2 version identification (`Upload-Draft-Interop-Version`,
    an Integer), 5 offset retrieval (`HEAD`), 6 upload append (`PATCH` with `application/partial-upload`), 7 cancellation
    (`DELETE`), 8.1 `Upload-Offset`, 8.2 `Upload-Limit`, 8.3 `Upload-Complete` (a Structured Field boolean, `?0` and `?1`), 8.4
    `Upload-Length`, 9 the media type, 10.1 the mismatching-offset problem type, 10.2 the completed-upload problem type.
  - **Unverified, to be checked by BL-2725 against the full text** (read through a summarizing fetch, not line by line): the
    exact status for a successful append (the fetched text says `201` recommended at completion and, in one sentence, says
    `Upload-Complete: ?1` on a partial success, which looks like a typo); whether `Upload-Complete: ?0` may appear in an append
    response; the keys and units of `Upload-Limit` (`expires` in seconds is assumed); whether a creation response with
    `Upload-Complete: ?0` must carry `Location`; and the `104` (Appendix A) wording. The decisions below say which of these
    they rest on.

  Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read
  2026-12-11) has no `--resumable-upload`. It sends each request by hand (`-X`, `-H`, `-I`, `--data-binary`), so no Surl byte
  is pinned here from a curl measurement; BL-2729 records and pins them. The Curl port is not evidence.

## Context

Read from source on 2026-12-11:

- `HttpRequestAnswerer.Uploads.cs` stores a `PUT` only under `--allow-uploads` (`IsServedUpload`): the body goes into a
  `ContentUploadSession` beside the target, committed only when all of it has arrived and any login accepts it; the limit is
  `ExposureOptions.MaxUploadBytes` (`--max-filesize`, 100 MiB for `surl`); `201` for a new file, `204` for a replaced one.
  Any other method is `405`.
- The report's repro on v0.1.18: with `--allow-uploads`, `OPTIONS` is `405`, and the draft's creation `PUT`
  (`Upload-Complete: ?0`, `Upload-Length: 110`, no body) is stored as an empty file and answered `201` with no `Location`.
- `--fault drop;after-bytes=N` counts the bytes the **server sends** (ADR-0124 amendment 2026-11-21). `command` on a `drop`
  needs `stage=command`, and `after-bytes` with `stage=command` is refused (ADR-0124 decision 4). So
  `--fault drop;after-bytes=<n>;command=PATCH`, the spelling the Surly recipe plans, is **refused today**, and even where it was
  accepted it would cut the server's *reply*, never the client's upload body. A broken append needs a fault that counts bytes
  the server *receives*; decision 9 adds it.
- `StoreChangedEvent` takes any `StoreName`, a custom change name, a `Name` and a `ByteCount`; `ISurlStore` is the open
  extension point (ADR-0200). `TimeProvider` and `IIdentifierRandom` are injected everywhere.
- Whether `Http1AnswerWriter` and `Http2StreamAnswerWriter` can write an interim (`1xx`) response before the final one was not
  established; decision 6 files the task.

## Decision

### 1. Placement (kind A, no new library)

The code goes in `Surl.Protocol.Http.UnitLibrary`: `ResumableUploads` (the instance's book of uploads in progress, thread-safe,
no static state, as `ScriptedHttpResponses` is), `ResumableUpload`, `TusRequest` and `DraftUploadRequest` (each reads its
protocol's headers), and `HttpRequestAnswerer`'s resumable-upload answers in a new partial file. Both protocols share the one
book, so a test sees one list. The code belongs to no second server, so no horizontal library is created and ADR-0002 is not
amended. `ResumableUploadStoreRegistration` is in `Surl.Composition.Stores` (decision 8). Kind A: `SURL_EXTENSIONS=0` does not
turn it off.

### 2. The opt-in: a separate `--resumable-uploads`

**Decided: a separate switch, `--resumable-uploads`, that needs `--allow-uploads`.** The `-K` file line is `resumable-uploads`.
Of the two options the task weighed:

- *Read the draft's fields as the switch* (a request with `Upload-Complete` is a resumable upload whenever `--allow-uploads` is
  on). Rejected. It changes what a request does that works today: a `PUT` carrying `Upload-Complete` is stored as a file now
  (the report's repro), and a client that sends the field to a server it does not know is entitled to that. "Defaults keep
  today's behaviour" is the rule, and a header an existing test might send is not a safe switch. It also leaves tus without a
  switch (`OPTIONS` and `POST` have no meaning today), so there would be two rules instead of one. And it hides a state-keeping
  feature (staged bytes in memory, expiry, a 64-upload cap) behind a header.
- *Fold it into `--allow-uploads`.* Rejected for the same reason: an instance that accepts whole `PUT`s would start answering
  `OPTIONS`, `PATCH` and `DELETE` and holding half-uploads.

`--resumable-uploads` without `--allow-uploads` is refused at start with `option resumable-uploads: needs --allow-uploads` (a
resumable upload is an upload: widening what a peer may do is off until asked for). Off, everything is as before: `OPTIONS` is
`405`, a `PUT` with draft fields is stored as a file, a `POST` or `PATCH` is `405`, and no `Tus-*` or `Upload-*` field is sent.

One more option, **`--resumable-upload-lifetime <seconds>`**: how long an upload may lie untouched before it expires (decision
5), 1 to 604,800, default 3600; it needs `--resumable-uploads` (`option resumable-upload-lifetime: needs --resumable-uploads`).
A third, `--resumable-upload-limit`, is not added: the size limit is `--max-filesize` (decision 4).

### 3. How a request is told to be one of the two protocols

Per request, and only with the opt-in:

- **tus** when the request carries `Tus-Resumable`, or is `OPTIONS` (which carries none: decision 7). A `POST` creates, `HEAD`,
  `PATCH` and `DELETE` on an upload URL read and change it.
- **Draft** when a `PUT`, `POST` or `PATCH` carries `Upload-Complete` (creation), or `HEAD`, `PATCH` or `DELETE` is sent to an
  upload URL without `Tus-Resumable`. `Upload-Draft-Interop-Version: 6` is expected. A value other than 6 is **not refused**:
  the draft says the server must not send a `104` then (section 4.2), so the request is answered as interop 6 without the
  interim response, and the exchange log notes the mismatch. A request with `Tus-Resumable` and `Upload-Complete` both is a
  `400` (`Tus-Resumable` and `Upload-Complete` select different protocols).
- Every other request is as before. A `PUT` without `Upload-Complete` is stored whole by ADR-0133 whether or not the opt-in is on
  (BL-2725's "a `PUT` without the draft's fields is stored as before").

An upload remembers the protocol that created it. A tus upload answers draft requests, and the reverse, with `400`: the two
carry different offsets' meaning in `PATCH` (decision 6), and mixing them is a test's mistake worth naming.

### 4. The upload URL, the destination, and where a half-upload lives

- **Upload URL form: `/.surl-uploads/<id>`**, returned in `Location` as an origin-relative path (the specs allow relative).
  The prefix starts with a dot, so the dot-file rule keeps the content store from serving or listing anything under it, and no
  served file can collide with it; a `GET` there is `404`, and a request for another method that is no upload method is `405`.
  `<id>` is 32 lower-case hex characters from `IIdentifierRandom`. **This is an identifier, not a secret**, so decision 6 of
  ADR-0124 (secrets are never seeded) is not engaged: with `--random-seed` a test gets the same URL every run, which is what a
  stand-in is for. The login of FR-014 judges every request to an upload URL as it judges a `PUT`; an upload is not tied to
  the account that created it.
- **Destination: the creation request's own path.** `POST /site/report.bin` (tus) or `PUT /site/report.bin` (draft) names the file
  the finished upload becomes. A creation path ending in `/` takes the file name from tus `Upload-Metadata` key `filename`
  (a plain name: no `/`, no `\`, no `..`, no control character, 255 bytes at most) and is `400` without one. The destination
  is mapped for the caller exactly as a `PUT`'s (`MapRequestPathForCaller`, share access, read-only files) and opened once at
  creation with the store's upload check (`OpenUploadAsync`, then disposed uncommitted) so a destination that could never be
  written is refused at creation with a `PUT`'s answer (`403`, `409` for a missing folder or a directory) instead of after a
  gigabyte. It is opened again at completion (decision 6).
- **Staging: in memory, never in the served folder.** An incomplete upload is a `byte[]` in `ResumableUploads`. A test needs no
  folder, instances run side by side on port 0, snapshot and restore are a copy, and nothing is left on disk after a crash or a
  cancelled test. A half-upload is invisible to every other server: FTP, SFTP and SMB list the folder and see nothing until
  completion, which is the cross-protocol rule of the stand-in (decision 6).

**Limits (ADR-0006), each refused before any byte is staged:**

| Limit | Value | Answer |
| --- | --- | --- |
| Declared length (`Upload-Length`) | `--max-filesize` (`MaxUploadBytes`) when above 0 | `413`; tus adds `Tus-Max-Size` |
| Bytes an upload holds | the same limit, checked on every append, also when no length was declared | `413`, the upload keeps its offset |
| Uploads in progress, both protocols | 64 | `507` with the ADR-0186 text, no upload created |
| Bytes staged in all uploads | 256 MiB | `507`, the append refused, the upload keeps its offset |
| One `PATCH` body | the room left in the upload and in the 256 MiB | as above |

### 5. Expiry, from `TimeProvider`

An upload expires **`--resumable-upload-lifetime` seconds after its last creation or append** (a sliding window), measured with
the injected `TimeProvider`. There is no timer and no thread: the book drops an expired upload when it is next looked up, listed or
counted, so a test with a fake clock that advances past the window gets `404` at once and the same result every run. An expired
upload is gone like a deleted one (`404`; tus allows `404` or `410`, and the draft says `404` for an inactive one), counts
no longer against the caps, and publishes `Expired`. tus advertises the `expiration` extension and sends `Upload-Expires` (an HTTP
date, RFC 9110) on the creation response, on every `PATCH` response and on `HEAD`. The draft's `Upload-Limit` carries the same
lifetime as `expires=<seconds>` (**unverified key and unit**, BL-2725 reads it) on creation, `HEAD` and `OPTIONS`.

### 6. The rules of each protocol

**tus 1.0.0** (BL-2724). Every response carries `Tus-Resumable: 1.0.0`.
- **`POST <destination>`** with `Tus-Resumable: 1.0.0` and `Upload-Length: <n>`: `201` with `Location`, `Upload-Offset: 0`
  is *not* sent (the spec's creation response has none), `Upload-Expires`. `Upload-Length: 0` creates an upload that is complete at
  once and stores an empty file. A missing or non-numeric `Upload-Length` is `400` (and `Upload-Defer-Length` is not offered:
  decision 13). `Upload-Metadata` is parsed (comma-separated `key base64`, unique non-empty keys) and kept, returned on `HEAD`, and
  a malformed one is `400`. A body on the `POST` is `400` (creation-with-upload is not advertised; decision 13).
- **`HEAD <upload>`**: `200` with `Upload-Offset`, `Upload-Length`, `Cache-Control: no-store`, `Upload-Expires` and the
  metadata.
- **`PATCH <upload>`**: needs `Content-Type: application/offset+octet-stream` (`415` otherwise) and `Upload-Offset`; **offset
  differing from the upload's: `409` and nothing changes**; **missing or other `Tus-Resumable`: `412` with `Tus-Version:
  1.0.0`** and the request is not processed; an unknown, completed-and-stored or expired upload is `404`. Success is `204`
  with the new `Upload-Offset` and `Upload-Expires`. A body that would go past `Upload-Length` is `413` and the upload
  keeps its offset.
- **Completion is by length**: when the offset reaches `Upload-Length` the file is stored in the served folder **before** the
  `204` is written, and the upload leaves the book. `HEAD` on it afterwards is `404`.
- **`DELETE <upload>` (Termination) is in**: `204`, the staged bytes are freed, later requests `404`. `X-HTTP-Method-Override`
  is not honoured (it is not part of any advertised extension).
- **Not read**: `Tus-Resumable` on `OPTIONS` is ignored, as the spec says.

**Draft, interop version 6** (BL-2725). Revision -05; the unverified points are listed under Oracle.
- **Creation**: a `PUT`, `POST` or `PATCH` with `Upload-Complete`. `?1` with a whole body is a plain complete upload that is
  *also recorded while it arrives* so that a connection cut mid-body leaves a resumable upload (the draft's optimistic upload
  creation, section 17.1); it is stored as a `PUT` is and answered as one. `?0` makes an upload that is not complete:
  `201` with `Location`, `Upload-Offset` (the bytes of the body received, 0 with none), `Upload-Complete: ?0` and
  `Upload-Length` when given. This replaces the repro's empty file. `Upload-Length` and `Content-Length`, when both are
  present and disagree, are `400` (section 4).
- **`104`** (Appendix A): when `Upload-Draft-Interop-Version: 6` is present the server sends `104 Upload Resumption Supported`
  with `Location` before reading a creation body (and `Upload-Limit` if known), so a client whose connection later breaks
  has the URL. Whether the answer writers can send an interim response on HTTP/1.1 and HTTP/2 is not known; **BL-2816 builds it**,
  and BL-2725 waits for it. Without it the `Location` of the final `201` is all a test gets.
- **`HEAD <upload>`**: `204` (`200` allowed by the draft; `204` chosen) with `Upload-Offset`, `Upload-Complete`, `Upload-Length`
  if recorded, `Upload-Limit`, `Cache-Control: no-store`. A `HEAD` carrying `Upload-Offset`, `Upload-Complete` or
  `Upload-Length` is `400` (section 5). An unknown upload is `404`.
- **`PATCH <upload>`**: `Content-Type: application/partial-upload` (other types `415`, an addition: the draft's media type is
  section 9), `Upload-Offset` and `Upload-Complete`. **Offset differing: `409`** with `Upload-Offset` set to the real one and a
  problem body of type `mismatching-upload-offset` (section 10.1: `expected-offset`, `provided-offset`). **Completion is by
  `Upload-Complete: ?1`** (and the offset plus body then equals `Upload-Length` if one was recorded, else `400`), or by the
  offset reaching a recorded `Upload-Length` with `?0` (`400`, the request says not complete while it is). Success answers
  `204` with `Upload-Offset` and `Upload-Complete: ?0` while incomplete and `201` at completion (the revision's
  recommendation; **unverified**, decision rests on the fetched text). An append to a stored upload is `404`
  here (the draft's `400 completed-upload` applies to an upload the server still knows; Surl forgets a stored upload at once,
  decision 10). A missing `Upload-Offset` or `Upload-Complete` is `400`.
- **`DELETE <upload>`** (cancellation, section 7) is in: `204`; carrying `Upload-Offset` or `Upload-Complete` is `400`.
- **Completion** stores the file as tus does.

**Completion, both protocols.** The staged bytes go to the content store through the same `OpenUploadAsync`, a `ContentUploadSession`
and `CommitAsync` a `PUT` uses, so the file is exactly what a `PUT` of those bytes would be: `--max-filesize`, a read-only file,
an `out-of-space` fault rule, replacement of an existing file, and the **content store's own change event** (every other server sees
the file the moment it exists, FTP, SFTP, SMB and `GET` included). A completion the store refuses (the destination became read-only,
`out-of-space`) answers a `PUT`'s status (`403`, `409`, `507`), **discards the upload** and publishes `Cancelled` with the reason:
a retry is a new upload. A login bound to the body (digest `auth-int`) judges the finished body at completion, as for a `PUT`.

### 7. `OPTIONS`, with and without the opt-in

- **Without** `--resumable-uploads`: unchanged (`405`, as the repro found; with `--webdav` it is WebDAV's answer alone).
- **With** it, on any path: `204` with `Tus-Resumable: 1.0.0`, `Tus-Version: 1.0.0`, `Tus-Extension: creation,expiration,termination`,
  `Tus-Max-Size: <n>` when a limit applies, `Upload-Limit: min-size=0, max-size=<n>, expires=<seconds>` (draft; `max-size`
  only with a limit), and `Allow`: `GET, HEAD, OPTIONS, PUT, POST` for a path in the served folder and `HEAD, PATCH, DELETE,
  OPTIONS` for an upload URL. (`Tus-Resumable` on an `OPTIONS` response is sent although the spec exempts `OPTIONS`; servers such
  as tusd send it, and a client ignores it.) With `--webdav` the answer is WebDAV's with these fields added; with the opt-in
  the `Allow` of both is merged. Extensions the server does not do are not advertised (decision 13).
- The login judges `OPTIONS` like any request.

### 8. The `uploads` store: seed, read, reset, snapshot, restore

A new in-memory store registered as `uploads` (ADR-0200; `ResumableUploadStoreRegistration`), present only when the opt-in is
on. Operations through the existing store tools of `Surl.Api`, `surl-mcp` and the control endpoint:

| Operation | What it does |
| --- | --- |
| `seed_upload` | creates an upload at a `path` with `bytes` (text or base64), optional `length`, `protocol` (`tus` or `draft`), `metadata`; returns its URL and offset. A test seeds a half-uploaded file so a client has something to resume |
| `list_uploads` | every upload in progress: URL, destination path, protocol, offset, length, expiry instant |
| `read_upload` | one upload's state and its staged bytes (base64, up to 1 MiB) |
| `cancel_upload` | removes one, as `DELETE` does |
| `expire_uploads` | removes every upload, as an elapsed lifetime would (for a host with no clock control) |
| `clear` | removes every upload |

**Reset empties the book; snapshot keeps every upload, its staged bytes, protocol, metadata and expiry instant, and restore puts
them back** (the instants are absolute, so a restored upload may already be expired against the clock, which is correct). An
incomplete upload is therefore **visible** to a test (`list_uploads`, `HEAD`) and cleared by reset. The finished file lives in the
content store and follows that store's reset, snapshot and restore.

### 9. Faults, and the one new key

The existing fault kinds apply to upload requests as to any HTTP request: `delay`, `error` (`stage=command`, scoped by
`command=PATCH` or `path`), `refuse-login`, `out-of-space` (at completion and at each append that would stage a byte past the
space left, `507`). `drop` at `stage=command` with `command=PATCH` resets the request's stream before the body is read.

**`drop;after-bytes=<n>;command=PATCH`, the Surly recipe's spelling, does not work and is not made to.** `after-bytes` counts bytes
the server sends (ADR-0124 amendment) and cannot be combined with `command`, so it cannot break an upload. The decision is a
**new key, `after-received-bytes`**, an amendment to ADR-0124 decision 4's key table:

- Kind: `drop` only. Value 0 to 2^31-1. Counts the bytes of **request body** the server has read for the matching request. It
  implies the command stage; `stage=accept` and `after-bytes` with it are refused (`key after-received-bytes cannot be given with
  key after-bytes`, `key after-received-bytes cannot be given at stage accept`). It takes the scope keys `command`, `path`,
  `account`, `listener`, `scheme` and `times`, so `--fault "drop;after-received-bytes=600;command=PATCH"` breaks the first append
  600 bytes in. A scheme that reads no request body ignores it, and `--aihelp` says so.
- When the count reaches N the body read is cut at N, **the N bytes are handed to the upload as received** (a resumable upload
  keeps and appends them, so `HEAD` reports offset N; a plain `PUT` discards its partial body, as a cut `PUT` always does), then the
  connection is aborted and no response is written. One `FaultAppliedEvent` is published (rule id, `Drop`, stage `Command`).
- A *`PATCH` cut at N bytes keeps them* is exactly what tus says a server does with the bytes that arrived: the client's next move
  is `HEAD`, then a `PATCH` from the reported offset.

BL-2813 builds the key (`FaultRule.AfterReceivedBytes`, the parser, `--fault` and `Surl.Api`'s `SurlFault`); BL-2727's and BL-2724's
fault tests use it.

### 10. Events: what the stream shows

`StoreChangedEvent` (ADR-0171: no new event kind), `StoreName` `uploads`, `Name` the upload URL, `ByteCount` the offset or bytes
concerned, one change name each: `Created` (offset after the creation body), `Seeded`, `Appended` (the bytes of that append),
`Completed` (the full length, once the file was committed; the content store's own change event for the destination follows
it), `Cancelled` (a `DELETE`, `cancel_upload`, or a refused completion, with the reason), `Expired`, `Reset`, `Restored`. The
exchange log and `get_exchanges` show every request as usual, so a test sees the creation, the dropped `PATCH`, the `HEAD` and
the resumed `PATCH` in order. No upload content is put in an event or the exchange log beyond its length (ADR-0182: the `Upload-Metadata`
values are base64 and are not logged).

### 11. The three hosts

- **`surl`**: `--resumable-uploads` and `--resumable-upload-lifetime`, also as `-K` lines (BL-2726).
- **`Surl.Api`**: `SurlServerOptions.ResumableUploads` (`bool`, default `false`) and `ResumableUploadLifetimeSeconds` (`int?`, `null`
  for the default), both composed as the options, and `SurlFault.AfterReceivedBytes` (BL-2727, BL-2813).
- **`surl-mcp`**: `start_server`'s `arguments` take both options (no new tool); the safety check that refuses what widens a peer
  without loopback also names `--resumable-uploads` beside `--allow-uploads`; the store tools reach `uploads`.
- **`--aihelp`**: the `http` topic's prose and one example (BL-2728); both options appear on the `http` and `testing` pages
  (`AiHelpTextTests`).

### 12. Time, randomness and determinism

Time is only `TimeProvider` (decision 5). Randomness is only the upload id from `IIdentifierRandom`, so `--random-seed` makes the
URLs repeat and nothing else is random. No `Sleep`, no static state.

### 13. What is not built here, and where it goes

Nothing is declined; these are tus extensions the first build does not advertise, filed as BL-2815 (creation-with-upload,
creation-defer-length, checksum, concatenation), each advertised in `Tus-Extension` only once built. The interim `104` is BL-2816.
The upload store and its operations (decision 8) are BL-2814, the fault key BL-2813. A newer draft revision (interop 7 and on) is
a new ADR when the Curl port or a test asks.

## Consequences

- A test breaks and resumes an upload with `--fault "drop;after-received-bytes=<n>;command=PATCH"`, not with the spelling in the
  recipe; the Surly book is told in the task's Log (BL-2813) and the recipe's spelling is recorded here.
- The report's repro is answered: with the opt-in a draft creation `PUT` makes an upload with a `Location` and stores nothing
  yet; without it nothing changes.
- A new store (`uploads`) and four filed tasks. The feature is memory-only, so 64 uploads and 256 MiB bound it.

## Alternatives considered

- **The draft's fields as the switch**, **folding into `--allow-uploads`**: rejected in decision 2.
- **Stage in a folder** (a temp or `.surl-uploads` directory): rejected: a test must not need a disk, snapshot would copy files,
  and a hidden folder inside the served root is exactly what other servers would show.
- **Stage in the served folder under a temporary name**: rejected: FTP, SFTP and SMB would list a half-written file.
- **Extend `after-bytes` to count received bytes on `command`-stage drops**: rejected: it would change what an existing key means
  (configuration only grows) and the same key would count two things.
- **A background expiry timer**: rejected: threads, and a result that depends on wall time rather than `TimeProvider`.
- **Per-account ownership of an upload**: rejected: a stand-in's tests share a login, and the draft and tus do not ask for it.
- **Let the Curl port's client be an `Integration` client**: rejected: ADR-0210 decision 2, kind A; the Curl port is never a client.

## Amendment 1 (2026-12-12, BL-2725): what draft -05's text says, and what Surl does

Decided by Claude under Stewart's delegation. Read on 2026-12-12 from
https://www.ietf.org/archive/id/draft-ietf-httpbis-resumable-upload-05.txt (through a fetch that paraphrases; sentences below
quoted only where short). It settles the points the Oracle section marked unverified:

- **Append success status (section 6).** "201 (Created)" is recommended for a complete upload and the section says an incomplete
  one is also answered `201`; its words "Upload-Complete field value set to true" for the incomplete case contradict section 4
  and the draft's own figure, which use false. Surl answers **`201` with `Upload-Offset` for every successful append**, with
  `Upload-Complete: ?0` while incomplete and `?1` at completion (the draft only forbids `?0` on a complete one). This replaces
  decision 6's `204` for an incomplete append.
- **`Upload-Complete` in a response.** Required in the `HEAD` answer (section 5) and for an incomplete creation (`?0`, section 4);
  otherwise only `?0` on a complete upload is forbidden. Surl sends it on every upload answer it makes.
- **`Upload-Limit` (section 8.2)** is a Dictionary with `max-size`, `min-size`, `max-append-size`, `min-append-size` and
  `expires` (integer seconds, the remaining lifetime). Surl sends `min-size=0`, `max-size` when `--max-filesize` applies and
  `expires` (seconds left, rounded up) on creation, `HEAD`, the `104` and `OPTIONS`; the others are not sent.
- **`Location` on a `?0` creation (section 4).** Required ("MUST return its URL in the Location header"); sent on the `201` and
  on the `104`.
- **The `104` (section 4, 4.1, 4.2, Appendix A).** "MAY send" one or more; the first sets `Location`, later ones must not, they
  may carry `Upload-Offset`. Servers MUST NOT send it when `Upload-Draft-Interop-Version` is missing or mismatching and MUST
  include that field in any they send. Surl sends one, `Location`, `Upload-Draft-Interop-Version: 6` and `Upload-Limit`, only
  for a creation naming interop version 6. It is written with the final answer through `HttpAnswer.InterimResponses`
  (BL-2816), so on HTTP/1.1 it reaches the client in the same write as the `201`, not before the body is read.
- **`HEAD` (section 5)** is `204` or `200`; Surl sends `204`. A `HEAD` carrying `Upload-Offset`, `Upload-Complete` or
  `Upload-Length` is `400`; `DELETE` carrying `Upload-Offset` or `Upload-Complete` is `400`.
- **Append errors (section 6).** Offset mismatch `409` with `Upload-Offset` and the section 10.1 problem
  (`mismatching-upload-offset`, `expected-offset`, `provided-offset`, `application/problem+json`); a body past the recorded
  length `400`; an inactive upload `404`. Surl adds `400` when `Upload-Complete` disagrees with the recorded length (`?1` short of
  it, `?0` reaching it), `415` for a media type other than `application/partial-upload`, `413` past `--max-filesize` and `507`
  for staging limits.
- **Creation by `?1`.** A `PUT` or `POST` saying `Upload-Complete: ?1` is a whole upload and is answered as before the draft
  (a `PUT` is stored by ADR-0133); the optimistic recording of decision 6 is not built. A creation `?0` has the body, if any, staged as
  the upload's first bytes, and `Upload-Length`, when given, is kept; without it the length is unknown
  (`ResumableUploadState.UnknownLength`) and `Upload-Complete: ?1` alone finishes the upload. A creation path ending in `/` is `400`.

## Amendment 2 (2026-12-12, BL-2815): the four tus extensions decision 13 left out are built

Decided by Claude under Stewart's delegation. Read from https://tus.io/protocols/resumable-upload (the extension sections of the
same names) on 2026-12-11. Decisions 6, 7 and 13 are amended: `Tus-Extension` now reads
`creation,creation-with-upload,creation-defer-length,expiration,termination,checksum,concatenation` and `OPTIONS` also sends
`Tus-Checksum-Algorithm: sha1`. Each extension is advertised because it is built.

- **creation-with-upload.** A creation `POST` may carry a body of `application/offset+octet-stream` (any other type is `415`;
  replacing decision 6's "a body is `400`"). The body is the upload's first bytes, appended as a `PATCH` at offset 0 would
  be: `201` with `Location`, `Upload-Expires` and `Upload-Offset`; a body reaching `Upload-Length` stores the file before the
  `201`. A body that is refused (past the length `413`, the staging limit `507`, the store's refusal at completion) leaves no
  upload behind (`cancelled`). A zero-length or final creation with a body is `400`.
- **creation-defer-length.** `Upload-Defer-Length: 1` in place of `Upload-Length` (anything else, or both, is `400`) makes an
  upload of unknown length (`ResumableUploadState.UnknownLength`). `HEAD` sends `Upload-Defer-Length: 1` and no `Upload-Length`
  until a `PATCH` carrying `Upload-Length` sets it; the length is then fixed (the same value again is accepted, another or one
  below the offset is `400`, one over `--max-filesize` `413`) and the upload completes by length as any other.
- **checksum.** A `PATCH` with `Upload-Checksum: sha1 <base64 digest>` is appended only when the body's SHA-1 matches; a mismatch
  is `460 Checksum Mismatch` with the chunk discarded and the offset unchanged. An unknown algorithm or a malformed field is
  `400` (the text says so for an unsupported algorithm). The check follows reading the body and precedes the offset check.
- **concatenation.** `Upload-Concat: partial` makes a partial upload, with `Upload-Length` or a deferred length; its path is
  never written (so a creation at a folder needs no `filename`), it stays in the book once whole, and `HEAD` sends
  `Upload-Concat: partial`. A creation with `Upload-Concat: final;<url> <url>...` (relative or absolute upload urls, no
  `Upload-Length`, no body) joins those partial uploads, in order, into the creation's destination, which is proved writable first
  and stored as a `PUT` would be (`201` with `Location`). A url that is missing, not partial or not yet whole is `400`; a joined
  size over `--max-filesize` `413`; a store refusal its `PUT` status, and in both cases the partial uploads stay. After a
  success the partial uploads are removed (`concatenated` events, as the text allows). The final upload is complete at
  once, so, as decision 6 says of every finished upload, a later `HEAD` of its url is `404`.
- **Events** gain the change name `concatenated` (one per partial upload removed), beside decision 10's.

## Amendment 3 (2026-12-12, BL-2887): draft -05 read raw, and a `?1` creation is recorded

Decided by Claude under Stewart's delegation. Amendment 1 and the Oracle section had read draft -05 only through a fetch that
paraphrases. This amendment re-reads the raw text.

- **Source.** https://www.ietf.org/archive/id/draft-ietf-httpbis-resumable-upload-05.txt, fetched on 2026-12-12 as a file
  (1,960 lines, "Expires 24 April 2025", October 2024), **SHA-256 `DF9A63EC9F08C4148375FA45A7681C8E598EC8229BE6AAD8258DF8D2B4DA4E3A`**.
  Read line by line: 3 overview (Figures 1 to 6), 4 creation, 4.1 feature detection, 4.2 version identification ("The current interop
  version is 6"), 5 offset retrieval, 6 append, 7 cancellation, 8.1 to 8.4 the fields, 9 the media type, 10.1 and 10.2 the problem
  types, 11 offsets, 12 redirection, 17.1 and 17.1.1 optimistic creation and upgrading, 17.2, 18 security, 19 IANA and Appendix A.
- **Amendment 1 against the raw text.** Every point it records agrees: section 6 does say "201 (Created) status code and the
  Upload-Complete field value set to true" for an incomplete append, where section 4 and Figure 5 say false (a typo of the draft,
  and Surl sends `?0`); `Upload-Limit` keys and `expires` in seconds (8.2); `Location` required on creation (4); the `104` rules
  (4, 4.2); `HEAD` `204` or `200` (5); `409` with the 10.1 problem; a body past the final size `400`. Two refinements: (1) section 4
  says the upload "is not automatically completed if the offset reaches the upload's final size", so a client must say
  `Upload-Complete: ?1`; Surl's `400` for `?0` reaching the length stays an addition for a test's clarity, not a draft rule; (2)
  section 6 allows any 2xx for a completing append (201 recommended), so `201` is a choice, not a requirement.
- **Where Amendment 1 disagreed.** Its last bullet said the optimistic recording of decision 6 "is not built". The raw text
  asks for it: section 4 ("If the server does not receive the entire request content ... it SHOULD append as much of the request
  content starting at its beginning and without discontinuities as possible", and then "MUST NOT be considered complete") and
  section 17.1.1, where a client upgrades a plain upload by adding `Upload-Complete: ?1` and the server "can create a resumable upload
  resource". The section number cited in decision 6 (17.1) is right.
- **Decision.** A `PUT` with `Upload-Complete: ?1` is stored and answered exactly as a `PUT` is (ADR-0133), and its body is recorded
  as it is read (`UploadRecordingBody`, up to the staging limit). Read to its end it leaves nothing behind. Cut part way, whether
  by a dropped or malformed body or by a `drop` fault with `after-received-bytes`, the bytes that arrived stay as an incomplete
  draft upload at the path, with `Upload-Length` recorded when the request gave a numeric one, and publish `created` and
  `appended`; a `HEAD` reports the offset with `Upload-Complete: ?0` and a `PATCH` of `application/partial-upload` resumes it. The
  recording is best effort and never changes the answer: it is skipped when 64 uploads are held, when the body is past the staging
  limit, and cancelled (`created` then `cancelled`) when the bytes already go past the recorded `Upload-Length`. A `POST` with `?1`
  is unchanged (it is no stored upload without a tus or draft creation). The `104` for a `?1` creation is not sent, since the answer
  writers send interim responses with the final answer (BL-2816), so the `Location` of a cut upload is found through the `uploads`
  store or the event stream.
