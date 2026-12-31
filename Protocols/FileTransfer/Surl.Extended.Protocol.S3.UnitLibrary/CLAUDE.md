# Surl.Extended.Protocol.S3.UnitLibrary

The `s3` server (ADR-0108): answers Amazon S3 REST requests over HTTP/1.1 on the shared
`ContentStore`, whose top-level folders are the buckets (ADR-0100 decision 2). An extended server
(ADR-0083): judged by the Amazon S3 API Reference, never by upstream curl (which has no `s3`) and
never by the Curl port. Namespace `Surl.Extended.Protocol.S3`.

`surl` serves `s3` through `Surl.Composition`'s `ExtendedProtocolServers.Compose`, which builds
`S3ProtocolServer` over the one content store, the one `ObjectMetadataIndex` of the served root, the
`s3` authentication policy and the clock. `s3` is an implicit-TLS scheme: the engine handshakes
(offering `http/1.1` alone) before this server sees the connection, so the server never handles TLS
(ADR-0108 Amendment 4; BL-421). `--s3-plaintext` is BL-860.

What it serves now (BL-418, BL-419, BL-712, BL-713), path style or virtual-hosted style:

- GetObject and HeadObject with no query - one `Range` (`206`, `416 InvalidRange`, several
  ranges ignored), the conditional fields with the GetObject page's precedence
  (`412 PreconditionFailed`, `304`), the object's stored header fields and `x-amz-meta-*`.
- PutObject (`PUT` with no query and no `x-amz-copy-source`): needs `--allow-uploads`, read from
  the store's `ContentExposureOptions` (off: `403 AccessDenied`, nothing read); checks
  `Content-MD5` (`400 InvalidDigest` malformed, `400 BadDigest` mismatched, old object kept),
  `x-amz-meta-*` at most 2 KiB (`400 MetadataTooLarge`), `Content-Length` (`411
  MissingContentLength`; chunked but not `aws-chunked` `400 InvalidRequest`), the
  announced length (an `aws-chunked` body's decoded length) against `--max-filesize` (`400 EntityTooLarge`, body left unread);
  creates the key's folders (a file in the way, or a folder at the key, is
  `409 InvalidArgument`; a key the store cannot hold `400 InvalidArgument` with `ArgumentName`
  `key`); streams the body through `S3UploadStream` into a content-store upload session
  (`400 IncompleteBody` when it ends early); answers `200` with the body's MD5 as `ETag`, and notes
  `PUT <target>: 200, <n> bytes stored at <location>` in the exchange log (the HTTP server's form;
  `<n>` the stored, decoded length; written only once the index accepted it, never for a refusal;
  BL-1554; not for the zero-byte folder object, UploadPart or CompleteMultipartUpload). A
  zero-byte `PUT` of a key ending in `/` creates the folder and records it as a folder object
  (`503 ServiceUnavailable` when the index is full). A write the store or a share
  refuses is `403 AccessDenied`, except an out-of-space fault rule (`ContentUploadSession.WasRefusedAsOutOfSpace`,
  BL-2543), which PutObject and CompleteMultipartUpload answer `503 ServiceUnavailable` as for a full index (S3 has
  no no-space error; the size-limit `400 EntityTooLarge` is unchanged).
- ListObjectsV2 (`GET /<bucket>?list-type=2`): a listing in ADR-0006's sense, so it needs
  `--list-directories` (off: `403 AccessDenied`). `S3BucketWalk` yields keys in UTF-8 binary
  order; `S3ListPage` applies `prefix`, `delimiter`, `start-after`, `max-keys` (default
  and cap 1000) and the continuation token (`S3ContinuationToken`: base64url of the last name);
  `S3ListObjectsV2` writes `ListBucketResult`. A folder is a key, `x/` (size 0, the empty-body ETag),
  only when a zero-byte PutObject of `x/` recorded it in the index as a folder object
  (`ObjectMetadataIndex.StoreFolderObjectAsync`; ADR-0108 Amendment 3, BL-728): the listing reads
  every folder object once and the walk yields `x/` just before the keys inside it. Every other
  folder - empty, made for a deeper key, made by another protocol, or in a share the caller reads -
  is not a key. The walk never enters a folder reached through a peer-made link (ADR-0242 decision 5).
- DeleteObject (`DELETE /<bucket>/<key>`, `S3DeleteObject`): needs `--allow-uploads` (off: `403`
  `AccessDenied`) and a login; removes the file, or for a key ending in `/` the folder only when it
  is empty; `204` for every key that holds no object (missing, a folder without the `/`, a key the
  store cannot hold, a non-empty folder); a delete the store refuses (`readonly` or read-only share)
  is `403 AccessDenied`.
- HeadBucket (`HEAD /<bucket>`): `200` with no body; a missing bucket, a top-level file or a share
  the caller may not read is `404` with no body.
- ListBuckets (`GET /` with no query, `S3ListBuckets`): needs `--list-directories` (off: `403
  AccessDenied`); the root's top-level folders and shares the caller may read plus every `--bucket`
  that maps to a folder, in UTF-8 binary order, as `ListAllMyBucketsResult` (`CreationDate` the
  folder's last-write time; `Owner` the signed account or `anonymous`). ADR-0108 Amendment 2.
- Multipart uploads (BL-713; ADR-0108 decisions 1, 3 and 7), each needing `--allow-uploads` (off: `403
  AccessDenied`) and a login, a key over 1024 bytes `400 KeyTooLongError`. `S3OperationRecognition` reads an
  object request's query: `POST ?uploads` CreateMultipartUpload, `PUT ?partNumber&uploadId` UploadPart (not
  with `x-amz-copy-source`), `POST ?uploadId` CompleteMultipartUpload, `DELETE ?uploadId`
  AbortMultipartUpload; every other object query (ListParts too) is `501`.
  - `S3CreateMultipartUpload`: `x-amz-meta-*` past 2 KiB `400 MetadataTooLarge`; a key the store cannot hold
    or ending in `/` `400 InvalidArgument`; creates the key's folders (`409` as for PutObject); opens an
    upload session at the key that is never committed - a hidden `.surl-upload-<guid>` dot-file beside the
    object - and answers `InitiateMultipartUploadResult` with a 32-digit lower-case hex `UploadId`. The
    request's fields are kept for the completed object's metadata.
  - `S3UploadPart`: `partNumber` 1 to 10000 (else `400 InvalidArgument`, `ArgumentName` `partNumber`);
    PutObject's body checks; appends the body to the upload's session and records `S3UploadedPart` (offset,
    size, MD5), replacing a part of the same number (its old bytes stay staged); answers `200` with the
    part's MD5 as `ETag`. The staged bytes of one upload are held to `--max-filesize`: past it the upload is
    aborted and the answer is `400 EntityTooLarge`.
  - `S3CompleteMultipartUpload`: the body (at most 1 MiB, `S3BoundedBodyStream`) is checked against the
    signed hash and `Content-MD5`, then read by `S3CompleteMultipartUploadDocument` (`400 MalformedXML`:
    not a `CompleteMultipartUpload` of `Part`s each with one `PartNumber` and one `ETag`, no part, more than
    10000; `Checksum*` elements skipped); `400 InvalidPartOrder` (not strictly ascending), `400 InvalidPart`
    (not uploaded or another ETag; quotes optional, hex of either case), `400 EntityTooSmall` (a part but
    the last below 5 MiB). The parts are copied into a fresh session committed over the key; the
    metadata from CreateMultipartUpload is stored with ETag `"<hex MD5 of the parts' MD5s>-<count>"`; the
    answer is `CompleteMultipartUploadResult` (`Location` is `http(s)://<Host or listen host><path>`). A
    refused completion leaves the upload open.
  - `S3AbortMultipartUpload`: `204`, the staged bytes discarded.
  - `S3MultipartUploads` (one per `S3ProtocolServer`, shared by its connections): at most 1000 open (the
    1001st CreateMultipartUpload `503 SlowDown`); every multipart request runs one at a time under its gate
    and first aborts each upload untouched for more than 24 hours on the injected `TimeProvider`. An
    unknown `uploadId`, or one created for another bucket or key, is `404 NoSuchUpload` with `UploadId`.
  - Staging beside the object, not under ADR-0100's `.surl/objects/uploads/`, because `ContentStore`
    refuses every write under `/.surl` (the same choice BL-715 made for Azure blocks); ADR-0108's record of
    it is BL-927.
- Virtual-hosted addressing (`S3VirtualHost`): `<bucket>.<domain>` for the exchange's listen
  host when it is a DNS name, `localhost`, `s3.amazonaws.com` and `s3.<region>.amazonaws.com`.
  `S3VirtualHost.RegionOf` reads the region a `Host` names, only from `s3.<region>.amazonaws.com`
  and `<bucket>.s3.<region>.amazonaws.com` (the region one label); every other host, a name under
  `s3.amazonaws.com` included, names none.

- The SigV4 check (BL-420, ADR-0108 decision 4 and Amendment 1), before the operation: `S3Login`
  asks the connection's `IHttpAuthenticationSession` (from `IAuthenticationPolicy.StartHttpConnection`)
  with `AwsSigV4Service = "s3"` and maps each `HttpAuthenticationRefusal` to its error: no
  `Authorization` `403 AccessDenied`, another scheme `400 InvalidArgument` (`Unsupported
  Authorization Type`), malformed `400 AuthorizationHeaderMalformed`, no `x-amz-content-sha256`
  `400 InvalidRequest`, unknown key `403 InvalidAccessKeyId`, bad signature `403
  SignatureDoesNotMatch`, date over 15 minutes off `403 RequestTimeTooSkewed`, body not the signed
  hash `400 XAmzContentSHA256Mismatch`. Under `--allow-anonymous` an unsigned read is served as
  anonymous and an unsigned write is `403 AccessDenied`. The signed account is the `ContentCaller`
  of every store call (`S3LoginResult`). PutObject hashes the body with SHA-256 in `S3UploadStream`
  and asks the body check before `Content-MD5` and before committing; any other operation reads and
  discards a signed body first. Each checked login's note goes to the log.
  - A refusal whose verdict carries `SignatureMismatch` (a configured account's wrong signature) is
    `SignatureDoesNotMatch` carrying it (`S3Error.SignatureMismatch`, BL-1702). `Surl.Authentication`
    refuses an `s3` signature on the head; `S3Login` carries a mismatch from a body check too, should
    the contract's verdict hold one. `S3ErrorBody` writes `StringToSign` then `CanonicalRequest` after `Message`: line
    feeds kept, other non-printables `?`, XML-escaped, not cut. `Surl.Authentication` has already
    written withheld values (a signed `x-amz-security-token`) as `****`. A bad chunk or trailer
    signature carries neither element, and a `HEAD` error has no body (ADR-0108 Amendment 12).
  - Before it asks the session, `S3Login` compares regions (BL-1698): when the `Host` names one
    (`S3VirtualHost.RegionOf`) and the credential scope names another (`S3CredentialScope.RegionOf`,
    compared exactly, case included), the answer is `400 AuthorizationHeaderMalformed`, the session
    is not asked, and the log takes `Login refused: the credential scope's region is not the region
    the Host names.`. A `Host` that names no region accepts a scope of any region.
  - `S3CredentialScope` reads the region, the third `/` part from the end of a credential of at
    least five parts, from the first `Authorization` field's first `Credential=` (scheme
    `AWS4-HMAC-SHA256` in any case), or, for a query with `X-Amz-Algorithm`, from
    `X-Amz-Credential` when that algorithm is exactly `AWS4-HMAC-SHA256` and there is no
    `Authorization`. Anything else (another provider's scheme or algorithm included) is not
    compared and is the session's to judge.

- Presigned URLs, `aws-chunked` bodies and checksums (BL-711, ADR-0108 decision 4.5):
  - A presigned URL is checked by `Surl.Authentication` (the session reads its `X-Amz-*` query); its
    refusals map to `403 AccessDenied` `Request has expired` (`SignatureExpired`), `400 InvalidArgument`
    (`ExpiryOutOfRange`; `ConflictingCredentials`, a query signature and an `Authorization` together).
    `S3RequestTarget` sets the seven `X-Amz-*` signature parameters aside, so a presigned GetObject is
    still a request with no query.
  - `S3ObjectBodyReader` reads PutObject's and UploadPart's body: `x-amz-content-sha256`
    `STREAMING-AWS4-HMAC-SHA256-PAYLOAD` or `STREAMING-UNSIGNED-PAYLOAD-TRAILER` is `aws-chunked`
    (`S3PayloadForm`), decoded by `S3AwsChunkedDecoder` (under `Content-Length` or HTTP chunked framing),
    each signed chunk checked against the login's `IHttpChunkSignatureChain` (`S3LoginResult.ChunkSignatures`;
    a bad one `403 SignatureDoesNotMatch`, signed chunks with no chain the same before the body), malformed
    framing or data not the `x-amz-decoded-content-length` `400 IncompleteBody`, no decoded length `411
    MissingContentLength`, any other `STREAMING-` value `501 NotImplemented`. `aws-chunked` is left out of the
    stored `Content-Encoding`. CompleteMultipartUpload's body is a document: `aws-chunked` there is `501`.
  - `S3ChecksumRequest` reads one `x-amz-checksum-crc32`, `-crc32c`, `-sha1` or `-sha256` field, or the one
    `x-amz-trailer` names on the trailer form (`S3ChecksumAlgorithm`): `crc64nvme` `501 NotImplemented`, two
    `400 InvalidRequest` (`MultipleChecksums`), a value that is not the digest's base64 or a trailer that
    cannot carry it `400 InvalidRequest` (`InvalidChecksum`). `S3Checksum` runs the body through it (CRC-32
    hand-written in `S3Crc32`, CRC-32C by `BitOperations.Crc32C`, SHA by `IncrementalHash`); after the signed
    hash and `Content-MD5`, a mismatch is `400 BadDigest` naming the algorithm, and a stored object or part
    echoes the field (`S3ReceivedChecksum.Field`) after its `ETag`. CompleteMultipartUpload's checksum fields
    describe the whole object and are not checked.

Every other request is `501 NotImplemented`. Object properties (`S3ObjectPropertiesReader`) come from `ObjectMetadataIndex` under the
key `S3IndexKey` gives - the path under the served root, a `--bucket` name replaced by its
content path, percent-decoded - and are computed here (MD5, default content type) for a file in a share the caller
reads, which the index does not key; PutObject's metadata is kept only for files the index keys.
Under the name of a share the caller may not read, the key is the one
`ContentStore.ObjectMetadataKeyFor` gives under `.surl/hidden-share-names/`, so that caller's
objects and folder objects keep their metadata as under a root name (ADR-0194, Amendment 1).

- `S3ProtocolServer` (public) - `IConnectionProtocolServer` over `Http1ConnectionServer`, and
  `IConnectionRefusalWriter` writing `503 SlowDown`.
- `S3RequestAnswerer` - the `IHttpRequestHandler`: addressing, login (`S3Login`), operation
  (`S3OperationRecognition`), bucket, then the operation.
- `S3PutObject`, `S3UploadStream`, `S3DeleteObject`; `S3CreateMultipartUpload`, `S3UploadPart`,
  `S3CompleteMultipartUpload`, `S3AbortMultipartUpload`, `S3MultipartUploads`, `S3MultipartUpload`,
  `S3UploadedPart`, `S3CompletedPart`, `S3CompleteMultipartUploadDocument`, `S3BoundedBodyStream`; `S3ListBuckets`; `S3ListObjectsV2`,
  `S3ListRequest`, `S3ListPage`, `S3BucketWalk`, `S3KeyOrder`, `S3ContinuationToken`;
  `S3QueryParameters`; `S3XmlElement` (one escaped element of a response body).
- `S3ObjectAnswer`, `S3Conditions`, `S3RangeSelection` - GetObject's head, conditions and range.
- `S3Reply`, `S3Error`, `S3ErrorBody` - every answer's `Date`, `Server` and `x-amz-request-id`
  (16 upper-case hexadecimal digits), and the XML `Error` body, one line unless it carries a
  signature mismatch's two elements (above); `Resource`, `Key`, `BucketName` and `ArgumentValue`
  echo the client's bytes as sent (still percent-encoded), printable ASCII only, cut to 1024
  characters, then XML-escaped.

`400 EntityTooLarge` and `400 IncompleteBody` (`S3Error.ClosesWithoutDrain`), wherever PutObject,
UploadPart or CompleteMultipartUpload answer them, are refusals: the XML `Error` body,
`Connection: close`, and no lingering drain (`HttpAnswer.DrainsBeforeClose` is `false`), so the
rest of a refused body is never read (ADR-0108 decision 7; BL-729).

The chosen-error fault (BL-980; ADR-0124 decisions 4 and 9): after the login is judged and before the
operation or the content store, `S3ChosenErrorFault` asks `ExchangeContext.Faults` at `FaultStage.Command`
through `HttpCommandFaults.FindAndApplyAsync` (BL-1179; ADR-0141: a `delay` rule holds the request, then it is served as usual; a `drop` rule aborts the connection with no byte of an answer, as an `HttpAnswer` with `DropsExchange`) - `scheme` `s3`, `account` the login (none when anonymous),
`command` the method, `path` `/<bucket>` or `/<bucket>/<key>` path style even when virtual-hosted, else the
path as sent, all still percent-encoded. An `error` rule whose reply is a status 400 to 599 and an error code
word (an ASCII letter, then letters and digits, at most 64) is answered as that status with the `Error` body's
`Code` the word and `Message` `This error was chosen by fault rule <id>.`, and publishes one
`FaultAppliedEvent` naming the path. A reply that does not fit, or a rule of another kind, is noted in the
exchange log and the request is served as without it. A refused login asks no fault point.

A head past `--max-request-head` is refused `400 RequestHeaderSectionTooLarge` with the `Error`
body (empty `Resource`), then closed (ADR-0108, decision 7; BL-720): `S3RequestAnswerer` is also
`Surl.HttpServing`'s `IHttpHeadNotReadRefuser`. Every other head that could not be read keeps
`Surl.HttpServing`'s standard refusal (`505`, `408`, `400`, each with ADR-0186's text body,
`HttpErrorText`, not an S3 `Error` document).

This library references `Surl.Protocol.Abstractions`, `Surl.Content` and `Surl.HttpServing`
(and through it `Surl.HttpMessage`), nothing else (`ProtocolIsolationTests`). It never
constructs a transport type. Tests replay request bytes written from the API Reference through
`InMemoryConnection` on an `InMemoryContentFileSystem`, judged by the hand-written
`UnitTestS3AuthenticationPolicy` (by default an unsigned request logs in as
`AKIAIOSFODNN7EXAMPLE`, so the operation tests need not sign); the signature arithmetic itself is
tested in `Surl.Authentication.UnitTests` (`AwsSigV4ServiceSignatureTests`) against the API
Reference's worked GET-object example, and (`AwsSigV4PresignedAndChunkedTests`) its presigned and
chunked-upload examples. Here the chunked example's chunk signatures are checked by the hand-written
`UnitTestChunkSignatureChain`, which accepts each only over the data hash the example signed.
