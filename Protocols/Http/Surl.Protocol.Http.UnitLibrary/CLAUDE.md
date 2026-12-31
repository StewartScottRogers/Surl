# Surl.Protocol.Http.UnitLibrary

Phase 1; HTTP/2 and HTTP/3 in Phase 6.

The HTTP server: HTTP/1.0 and HTTP/1.1 first, then hand-built HTTP/2 and HTTP/3. It serves
the content store and answers every method, body framing, range and conditional request,
redirect, content encoding and authentication challenge upstream curl can exercise.

**URL schemes answered:** `http`, `https`, and the `/ipfs/` and `/ipns/` gateway paths upstream curl turns `ipfs://` and `ipns://` URLs into

This library references `Surl.Protocol.Abstractions.UnitLibrary`, and may also reference
the horizontal libraries in ADR-0002 decision 3's table, as later ADRs amend it - nothing
else. Today it references `Surl.Content.UnitLibrary` (the content store),
`Surl.HttpMessage.UnitLibrary` (ADR-0070: the request-head reader and its head timeout, the
request and response head types, `HttpStatus` and body framing) and `Surl.HttpServing.UnitLibrary`
(ADR-0084, decision 1: `HttpRequest`, `HttpAnswer`, request bodies and `100 Continue`, response
writing, persistence, the lingering-close drain and the `Http1ConnectionServer` loop), with
`Surl.Http2.UnitLibrary` and `Surl.Http3.UnitLibrary` for the HTTP/2 and HTTP/3 connections (ADR-0086), `Surl.Hpack.UnitLibrary` for the
header fields HTTP/2 carries, and `Surl.Quic.UnitLibrary` and `Surl.Qpack.UnitLibrary` for
HTTP/3 (ADR-0081, ADR-0082). Method dispatch, content responses and the authentication flow stay here.

Answering is split from HTTP/1.x framing (ADR-0081, decision 8). `HttpRequestAnswerer`,
the server's `IHttpRequestHandler`, decides each answer - an `HttpAnswer` of status, fields, `HttpAnswerBody` and whether it is
a refusal - from an `HttpRequest` whose `IHttpRequestBody` it may read or leave unread, and
never asks which HTTP version carried it. The HTTP/1.x side is `Surl.HttpServing`'s
`Http1ConnectionServer`, which `HttpProtocolServer.ServeAsync` constructs with the answerer
for each connection. Keep version
questions out of the answerer: an HTTP/2 or HTTP/3 writer reuses it as it is.

The login check sees a `host` field from `:authority` on HTTP/2 and HTTP/3: when a request has an
`Authority` and no `host` field, `HttpRequestAnswerer` hands the authentication session its fields
with `("host", Authority)` added, as upstream curl signs `host` and sends it as `:authority`
(ADR-0043 amendment, BL-1548); `HttpRequest.Fields` itself is unchanged.

`HttpRequestAnswerer` judges every login, a body-bound one included, with the exchange's token, never the
token it was called with: a client resetting an HTTP/2 stream must not cut a failed login's refusal delay
short (BL-3125). The reset request then goes no further and is never answered.

A command-stage fault rule's delay is held on the token the request was answered with, so a client resetting an
HTTP/2 stream ends it and the stream's handler (BL-3094). An HTTP/3 request stream's token has no per-stream
reset, so the delay alone runs under `Http3RequestStream.UntilClientAbandonsAsync` (`Http3StreamHold`; BL-3133,
BL-3167): the client's `RESET_STREAM` or `STOP_SENDING` ends it and the stream is left unanswered. The request's
body carries the stream (`IHttp3StreamRequestBody`), so a body that replaces it must carry it on.

The answerer maps each `GET` and `HEAD` with `ContentStore.MapRequestPathForCaller`: the caller is
the account the verdict's `AccountName` names (an empty or absent one is anonymous) on the exchange's
`Scheme`. A share the caller may not read answers as a missing path, the same `404` with ADR-0186's
text body (ADR-0102 decisions 2.2, 2.3).

Directory index (ADR-0006 Amendment 10): when the content store lists directories (`--list-directories`),
`HttpRequestAnswerer.DirectoryIndex.cs` answers a `GET` or `HEAD` of a directory: `200` with
`HttpDirectoryIndex`'s HTML when the path ends in `/`, else `301` with a relative `Location` (the last
segment re-encoded, then `/`). Without the option a directory is the `404` a missing path is.

A `GET`'s `Range` is read by `HttpRangeSelection` (ADR-0133 decision 1): one satisfiable `bytes`
range is answered `206` with `Content-Range`, one naming no byte `416` with
`Content-Range: bytes */<length>`, several ranges `206` as `multipart/byteranges` with the fixed
boundary `SURL_BYTERANGES` (`HttpByteRangesBody`; overlapping ranges coalesce; ADR-0133 Amendment 1),
and other units, bad syntax, more than 100 ranges, an `If-Range` that is neither the exact
`Last-Modified` nor the strong `ETag` the answer carries (spaces and tabs around it ignored;
ADR-0184 decision 6) or an `If-Range` sent twice, whatever its values (ADR-0133 Amendment 2), get
the whole file `200`. Under `--allow-uploads` a `PUT` is
answered by `HttpRequestAnswerer.Uploads.cs` (ADR-0133 decision 2), mapped for the same caller: the
body is copied through `HttpUploadStream` into a content-store upload session, hashed when a login
binds the body, and committed only once all of it arrived and the body check accepted it - `201` new,
`204` replaced, `403` not permitted (a read-only file included, refused when the session is opened or,
marked since, at commit; ADR-0198), `409` a directory or no such directory, `413` past the limit, `507 Insufficient Storage` when an out-of-space
fault rule refused the commit (`ContentUploadSession.WasRefusedAsOutOfSpace`; BL-2534).
Without `--allow-uploads` a `PUT` is the `405` every unserved method is.

A fault rule's chosen error (ADR-0134 decision 1) is answered by `HttpRequestAnswerer.Faults.cs`: the
plan is asked through `Surl.HttpMessage`'s `HttpCommandFaults` once a request is let in (a body-bound
`PUT` once its body check accepts), before the upload limit and the content store; the answer has the
reply's status and ADR-0186's text body for it (the rule's `body=` text instead when it has one;
none after a `HEAD`'s head), keeping the connection as a `404` does, or is a refusal when a body was
announced and not read.
A chosen `401` sends the session's `CreateChallenges` values as `WWW-Authenticate` fields, in
order (RFC 9110 section 11.6.1; ADR-0134 Amendment 1), in place of the let-in verdict's values,
which are at most a login success token (Negotiate's final token), never a challenge; when the
session offers none, it goes without one and the exchange log notes that. Every other chosen status,
`407` included, gains no challenge and keeps the verdict's values unchanged.

The HTTP/2 frames, streams, flow control and connection (RFC 9113; ADR-0081 decisions 4 to 7;
ADR-0090) live in `Surl.Http2.UnitLibrary` (ADR-0086 decision 1, moved by BL-409); its `CLAUDE.md`
describes them. This library keeps what is HTTP-server specific: `HttpProtocolServer.ServeAsync` reads the first bytes of a cleartext connection, or of a TLS
connection whose `TlsSession.ApplicationProtocol` is `h2` (a TLS connection that agreed
`http/1.1` or no ALPN goes straight to `Http1ConnectionServer`; ADR-0081 decision 2), with
`Http2ConnectionPreface` and hands it over on the whole preface, or gives the bytes back
through `AlreadyReadBytesConnection` to `Http1ConnectionServer`, whose handler is
`Http2CleartextUpgradeHandler` on a cleartext connection (over TLS it is the answerer itself,
since `h2c` is cleartext only): a request `Http2CleartextUpgrade` accepts for `Upgrade: h2c`
is answered `101` with an `IHttpConnectionTakeover` that runs
`Http2ConnectionServer.ServeUpgradedAsync` over `HttpConnectionReaderConnection`, so the bytes
the HTTP/1.x reader already holds come first (ADR-0091). Either way the connection's
`IHttp2StreamHandler` is `Http2StreamAnswerWriter`: for each request stream it first resets
`HTTP_1_1_REQUIRED` a stream whose `authorization` names NTLM or Negotiate, unseen by the
answerer, so no connection-bound handshake starts (ADR-0081 decision 7; BL-602), then builds an
`HttpRequest` whose body is an `Http2HttpRequestBody` (the stream's `DATA` against the upload
limit, with the interim `:status 100` for `expect: 100-continue`), has the same
`HttpRequestAnswerer` decide the `HttpAnswer`, resets the stream `PROTOCOL_ERROR` when the body
did not add up to its `content-length`, resets it `HTTP_1_1_REQUIRED` when the answer is a `401`
whose every challenge is NTLM or Negotiate, and writes the answer as one header block and `DATA`
within the client's windows, resetting `INTERNAL_ERROR` when a content-store file cannot be sent
whole. A size limit's `413`, the one answer the answerer marks `AsksForWriteDeadline`, is written
through `Http2RequestStream.TryWriteLimitRefusalAsync`: not written within one second, it is noted
in the exchange log and the whole connection closes, never aborted (ADR-0006 amendment 7;
BL-2206). Every other answer on a stream, other refusals and a fault rule's chosen `413` included,
has no write deadline.

The first head clock (ADR-0006, amendment 6): `HttpProtocolServer.ServeAsync`'s preface read has
`ExchangeContext.GetFirstHeadTimeLeft()` - the head timeout less the time since
`FirstHeadClockStartTimestamp`, or the whole head timeout when that is `null` - and closes with no
bytes when it runs out. The HTTP/1.x first head after a mismatched preface takes what is then left of
the same clock (`HttpConnectionReader`; with a `null` start, a whole head timeout of its own). Later
HTTP/1.x heads have the whole `Limits.HeadTimeout`, and HTTP/2 header blocks their own clock
(ADR-0081 decision 5). The connection refusal's preface read (the engine's deadline) and HTTP/3
(ADR-0082 decision 7) do not use it. A test clock used with the start overrides `GetTimestamp` and
`TimestampFrequency`, as the tests' `ManualTimeProvider` does.

The HTTP/3 connection (RFC 9114; ADR-0082 decisions 7 to 9 and its Amendment 1) - frames, the
control and QPACK streams, `SETTINGS`, `GOAWAY` and request streams - lives in
`Surl.Http3.UnitLibrary` (ADR-0086 decision 2, moved by BL-410); its `CLAUDE.md` describes it.
`surl --http3` serves it through `Http3ProtocolServer` (BL-384), the `IDatagramProtocolServer` for
`https`'s UDP side: one `Surl.Quic` `QuicDatagramFlowServer` per flow with the server certificate,
`--idle-timeout` as QUIC's idle timeout and the head timeout as the handshake's, and
`Http3ApplicationProtocol`, which starts the connection's authentication session with the TLS 1.3
session QUIC agreed - its `ClientCertificate` the one the handshake verified when the server was
given a client-certificate trust check (`--cacert`, BL-741, ADR-0082 Amendment 5;
`RequiresClientCertificate`) - and serves the connection with `Surl.Http3`'s `Http3ConnectionServer`, its
`Http3ServerOptions` naming `server: surl` for the `431` the connection writes itself. Cancelling
the exchange before the handshake completes stops the flow at once; after it, the HTTP/3 server
answers it. The exchange's `ShutdownToken` is the flow server's closing-end token (ADR-0196, BL-2312):
on shutdown the flow ends at once after the close, never waiting out QUIC's closing or draining state;
a limit cancellation still holds it (ADR-0082 Amendment 6). A flow past `--max-connections` or `--max-connections-per-address` is refused
through its `IDatagramRefusalWriter` with `Surl.Quic`'s `QuicConnectionRefusal`: one Initial holding
`CONNECTION_CLOSE` `CONNECTION_REFUSED` for a version 1 Initial, no bytes for anything else (BL-740).
It is an `IGracefulCutDatagramProtocolServer` (BL-1801, ADR-0188 amendment 5): a flow a `close=graceful` drop fault cuts
is closed by `Surl.Quic` with `CONNECTION_CLOSE` `NO_ERROR`, with no `GOAWAY`.
With `--http3`, `HttpProtocolServer` wraps its answerer in `AltSvcAdvertisingHandler`
on every TLS connection, adding `Alt-Svc: h3=":<port>"; ma=86400`. The connection's
`IHttp3RequestStreamHandler` is `Http3StreamAnswerWriter`: for each request stream it first resets
and stops `H3_VERSION_FALLBACK` a stream whose `authorization` names NTLM or Negotiate, unseen by
the answerer (ADR-0082 decision 9; BL-709), then builds an
`HttpRequest` whose body is an `Http3HttpRequestBody` (the stream's `DATA` against the upload
limit, with the interim `:status 100` for `expect: 100-continue`), has the same
`HttpRequestAnswerer` decide the `HttpAnswer`, resets the stream `H3_MESSAGE_ERROR` when the body
did not add up to its `content-length`, resets it `H3_VERSION_FALLBACK` when the answer is a `401`
whose every challenge is NTLM or Negotiate, and writes the answer as `HEADERS` and `DATA` frames and
`FIN`, resetting the response `H3_INTERNAL_ERROR` when a content-store file cannot be sent whole.
Its tests drive it over the in-memory QUIC test connection, `Http3TestClient`, a subclass of
`Surl.Http3.TestClient.UnitTests` `Http3TestQuicClient` (referenced), which starts from pinned
upstream curl's recorded Initials (`Fixtures/h3-client-initial`).

Extended CONNECT handlers (ADR-0086 decision 3, ADR-0227 decision 1; BL-2782): `Http3ProtocolServer.ExtendedConnectHandlerFactories` (init-only, null for none) are functions from a connection's `ExchangeContext` and `IHttpAuthenticationSession` to an `IHttp3ExtendedConnectHandler`; `Http3ApplicationProtocol` calls each once per QUIC connection and puts the results in that connection's `Http3ServerOptions.ExtendedConnectHandlers`, which makes its `SETTINGS` carry `SETTINGS_ENABLE_CONNECT_PROTOCOL`. The server knows only the interface (`Surl.Composition` hands in the WebSocket server's handler), so no protocol server references another. With none, every connection is as before.

Cookies (ADR-0189; BL-1660, BL-1674): `CookieHandler` wraps each connection's answerer - HTTP/1.x,
HTTP/2 streams and the `h2c` upgrade under `HttpProtocolServer`, HTTP/3 streams under
`Http3ProtocolServer`. It publishes a `CookieReceivedEvent` for each pair of each `Cookie` request
field before the reply, and adds a `Set-Cookie` field (`set-cookie` on HTTP/2 and HTTP/3) after
every other field for each `CookieDefinition` the server was constructed with whose `OnPath` and
`OnListener` match. With none configured the reply is unchanged. Each server takes its cookies,
from `Surl.Cookies.UnitLibrary`, as a constructor argument; neither reads command-line options.

Response header fields (ADR-0209; BL-2617): `ResponseHeaderHandler` wraps the `CookieHandler` of each connection for
HTTP/1.x, HTTP/2 streams, the `h2c` upgrade and HTTP/3 streams, and appends a field for each
`ResponseHeaderDefinition` (path pattern, name, value) whose pattern matches the request path (query and fragment
ignored; `*` matches every path, otherwise `*` matches any run, case-sensitive) after every field the answer already has
and its cookies, in the order given; a repeated name stays two lines and the value is written as given. It reaches every
answer the handler gives (files, routes, refusals, `304`, `HEAD`). `HttpProtocolServer.ResponseHeaders` and
`Http3ProtocolServer.ResponseHeaders` (init-only, null for none) carry the list; parsing the option is BL-2618's.

The upstream test cases' server half (ADR-0080 decision 2; BL-391) is a test seam the shipped
`surl` never composes: `Surl.Conformance.UnitTests` composes `HttpUpstreamTestCaseServer` with one
case's `HttpUpstreamTestCaseReplies` (its reply parts by name as bytes and its `<servercmd>`
lines). Before the first request, `HttpUpstreamTestCaseProxyHeader` reads past a PROXY protocol
version 1 header (`--haproxy-protocol`, `--haproxy-clientip`; BL-681), recorded as the first
received line; one with no CRLF within 107 bytes closes the connection with no bytes. The shipped
`HttpProtocolServer` does not read PROXY headers. The server reads each head with `Surl.HttpMessage`'s reader and its body as framed
(`HttpUpstreamTestCaseRequestBody`; no `100 Continue` is ever written), then sends the part
`HttpUpstreamTestCasePartNumber` picks verbatim: FILEFORMAT.md's `NUM` from the run of digits
right after the last `/` of the whole request target, query included, up to the first non-digit
(`/data/10240002.txt` gives part 2; for `CONNECT`, the digits the host name ends in) and the `Authorization` (else `Proxy-Authorization`)
scheme, `swsbounce` moving the case's next request to the next part. The connection stays open
unless `swsclose` is in the part or the commands; a missing part closes it with no bytes.
`HttpUpstreamTestCaseServerCommands` holds `auth_required`, `connection-monitor` (records `[DISCONNECT]` and a line feed when a connection ends), `idle`, `no-expect`, `skip:`,
`swsclose`, `writedelay:` (a pause on the exchange's `TimeProvider` between the reply's lines)
and `Testnum`; any other command throws `NotSupportedException`, as the selector skips such a
case first. `ReceivedBytesRecordingConnection` records every byte read, in arrival order, as
`HttpUpstreamTestCaseReplies.ReceivedBytes` for the case's `<protocol>`, and each read as a line
of `ReceivedSegmentLog` (connection number, read number, size, escaped bytes) that a timed-out
case's timeout output carries (BL-2367).

Referencing another protocol server is a
build break, and `Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003).

Scripted answers (ADR-0201, BL-2539): `HttpProtocolServer.ScriptedResponses` and `Http3ProtocolServer.ScriptedResponses` (init-only, null for none) hold the instance's one `ScriptedHttpResponses`, which `HttpRequestAnswerer.ScriptedResponses.cs` asks once a request is let in, after a fault rule's chosen error and the upload limit and before the content store and method dispatch: the first route that matches (a method or `*`; a path pattern in which `*` matches any run) answers its status, fields and body, and the request, its body read through a 1 MiB cap, is kept for the test to read back. A route may carry interim (1xx) responses (`ScriptedHttpRoute.InterimResponses`, BL-2826; at most 8, 16 fields each, 101 and framing fields refused, each refusal an `ArgumentException` naming `interim`): they are the answer's `HttpAnswer.InterimResponses`, written before the final head, and a fault's answer carries none. With no route nothing changes. Routes are added through `Surl.Composition`'s `routes` store.
OpenID provider (ADR-0211; BL-2626): `HttpProtocolServer.OpenIdProvider` and `Http3ProtocolServer.OpenIdProvider` (init-only, null for none) carry the instance's one `Surl.OpenIdProvider.OpenIdProvider`; parsing its options is BL-2627's. With one, `OpenIdProviderHandler` is the innermost decorator of each connection's answerer (HTTP/1.x, HTTP/2 streams, the `h2c` upgrade and HTTP/3 streams, under `AltSvcAdvertisingHandler`, `CookieHandler` and `ResponseHeaderHandler`): a request whose path (query ignored) the provider claims skips the login, is answered first by a fault rule's chosen error (`HttpRequestAnswerer.AnswerChosenErrorAsync`) and otherwise by the provider; every other request goes to the answerer unchanged. `OpenIdProviderAuthenticationSession` wraps the policy's session: an `Authorization: Bearer` token the provider holds live is a login (one `LoginJudgedEvent`, mechanism `bearer-oauth2`, account the principal's name; `refuse-login` still refuses it); any other request, and any token the provider does not honour, is judged by the policy as before, an expired or revoked token's `401` carrying `Bearer realm="surl", error="invalid_token"`. With no provider nothing is wrapped and every answer is unchanged. The exchange log holds neither the body of a request to a claimed path nor the body of its response (ADR-0211 decision 2, last bullet; ADR-0182 amendment 38; BL-2787): `CreateRedactor` of `HttpProtocolServer` (`HttpConnectionBytesRedactor`, an `ISentBytesRedactor`) and of `Http3ProtocolServer` (`Http3RequestBytesRedactor`) is given `provider.Claims(HttpRequestAnswerer.RequestPath(target))` as its predicate, `null` with no provider. Bodies are `****` in the log; the event stream keeps them raw.

WebDAV (ADR-0213; BL-2652): `HttpProtocolServer.WebDav` and `Http3ProtocolServer.WebDav` (init-only, null for none) carry the instance's `Surl.WebDav.PropfindAnswerer`; the `--webdav` option that sets it is BL-2653's. With one, `HttpRequestAnswerer.WebDav.cs` answers after the login, the fault rules and the routes and before the content store: `PROPFIND` is read into a 1 MiB-capped body and handed to the library (`207`, or its plain errors given ADR-0186's text), `OPTIONS` is `200` with `Allow: OPTIONS, GET, HEAD, PROPFIND` (`PUT`, `MKCOL`, `DELETE`, `COPY` and `MOVE` too under `--allow-uploads`, and `PROPPATCH`, `LOCK` and `UNLOCK` after them when a `WebDavState` is given), `DAV: 1` (`DAV: 1, 2` under `--allow-uploads` with a `WebDavState`: RFC 4918 section 18.2, class 2 means LOCK is supported) and `Content-Length: 0`, and `PROPPATCH`, `LOCK` and `UNLOCK` are `501` with no `WebDavState` (until BL-2857 composes one). `COPY` and `MOVE` (BL-2859; RFC 4918 sections 9.8 and 9.9) go to `Surl.WebDav`'s `CopyMoveAnswerer` through the same write path as `MKCOL` and `DELETE` (so `405` with the read-only `Allow` without `--allow-uploads`, and a login like a `PUT`'s): the `Destination`, `Overwrite`, `Depth` and `If` fields and the `Host` field (else the request's authority; HTTP/2 and HTTP/3 `:authority`) are handed over, the body is discarded, and `WebDavState` is optional (with it, section 7's locks on source and destination hold). The answer is `201` (`Content-Length: 0`) new, `204` (no `Content-Length`) replaced, `207` partial failure, `400`, `403`, `404`, `409` no folder above the destination, `412` `Overwrite: F` over an existing destination, `423` locked, `502` a `Destination` on another authority; a `Destination` or source that climbs out of the served root is refused by the content store's mapping and nothing is written outside it. Each change publishes the content store's `StoreChangedEvent` with the exchange's ID. `PROPPATCH`, `LOCK` and `UNLOCK` (BL-2858; RFC 4918 sections 9.2, 9.10 and 9.11) go to `Surl.WebDav`'s `ProppatchAnswerer`, `LockAnswerer` and `UnlockAnswerer` through the same write path as `MKCOL` and `DELETE` (so `405` with the read-only `Allow` without `--allow-uploads`): the `PROPPATCH` and `LOCK` bodies are read through a 1 MiB cap (one byte more, so `413` can be told), the `If`, `Lock-Token`, `Timeout` and `Depth` fields are handed over, a `LOCK` is `200` or `201` with `Lock-Token` and the `lockdiscovery` body or `423`, an `UNLOCK` is `204` (no `Content-Length`) or `409`, a `PROPPATCH` is `207`. `MKCOL` and `DELETE` (BL-2821; RFC 4918 sections 9.3 and 9.6) go to `Surl.WebDav`'s `MkcolAnswerer` and `DeleteAnswerer` (with the `WebDavState` locks when given; section 7) only under `--allow-uploads`, else `405` with the read-only `Allow` as a refusal: `MKCOL` is `201` (`Content-Length: 0`, no body, as a `PUT`'s `201`), `405`, `409`, `415` (any body); `DELETE` is `204` (no `Content-Length`, RFC 9110 section 8.6), `207`, `404`, `423`; both are `423` when a lock is in the way and `If` does not submit its token. A `DELETE` body is discarded, a `MKCOL` body is read through a one-byte cap. The same answer serves HTTP/1.1, HTTP/2 and HTTP/3 through `HttpAnswerBody.None`. Every `405` carries the same `Allow`. The login rule judges every method but `GET`, `HEAD`, `OPTIONS` and `PROPFIND` as a write (`OPTIONS` and `PROPFIND` stay writes with WebDAV off, where every answer is as before). A `PROPFIND` of a login that binds the body (`BodyCheck`) is copied once, through `CappedCaptureStream` with an `HttpUploadStream` hashing every byte, and the kept bytes (the same 1 MiB cap, so `413` as without a check) are handed on as a `BufferedRequestBody` (BL-2817). WebDAV locks (BL-2855): `HttpProtocolServer.WebDavState` and `Http3ProtocolServer.WebDavState` (init-only, null for none) hand the answerer a `Surl.WebDav.WebDavState`; with it and `WebDav` both set, `AnswerPutAsync` asks `WebDavLockGuard.RefusalOf` (RFC 4918 sections 7.4, 7.5, 10.4) before any upload is opened, `ChangesResource` over an existing file with its strong ETag, `AddsMember` for a new one: `423 Locked` with the `lock-token-submitted` body when `If` does not submit the token, `412` when `If` has a list for the resource and none holds, `400` for a malformed `If`, and the request body is left unread (a body-bound login is abandoned). With `If: (<token>)` the `PUT` is stored as before; with no state or no `WebDav` nothing changes. Composition does not yet give the server a state (BL-2857).

Event streams (ADR-0220; BL-2717): `HttpProtocolServer.EventStreams` and `Http3ProtocolServer.EventStreams` (init-only, null for none) carry the instance's `ServerSentEventStreams`, which `HttpRequestAnswerer.EventStreams.cs` asks after the routes and before WebDAV and the content store. A `GET` of a stream's path (query ignored) is `200` with `Content-Type: text/event-stream` and `Cache-Control: no-store` and a `HttpAnswerBody.Streamed` made by `ServerSentEventResponseBody`: the `retry` head, then each item from the `Last-Event-ID` resume point, one flushed piece each (HTTP/1.1 chunks, HTTP/1.0 close-delimited, `DATA` frames on HTTP/2 and HTTP/3); an open stream waits on the injected clock and the exchange's cancellation, writes `: keep-alive` after `keepalive_ms` and waits `pace_ms` between the events it replays. It is `204` when the stream ended, or is finite and nothing follows the resume point. `HEAD` is the same head with no body, any other method `405` with `Allow: GET, HEAD`, a route overrides a stream, and a reader past 256 is `503` with `Retry-After: 1`. A command-stage drop rule with after-bytes scoped to the path cuts the stream after that many bytes of its text (ADR-0220 amendment 1). Adding streams to the book is the `sse` store's (BL-2719).

Resumable uploads (ADR-0221; BL-2724): `HttpProtocolServer.ResumableUploads` and `Http3ProtocolServer.ResumableUploads` (init-only, null for none) carry the instance's `ResumableUploads` book (64 uploads, 256 MiB staged in memory, a sliding expiry judged against the exchange's `TimeProvider`; the option that sets it is BL-2726's). With one and `--allow-uploads`, `HttpRequestAnswerer.ResumableUploads.cs` answers tus 1.0.0 after the routes and event streams and before WebDAV: `OPTIONS` `204` with the `Tus-*` fields, `POST` with `Tus-Resumable` creates (`201`, `Location: /.surl-uploads/<id>`, destination the request path or, at a folder, the `Upload-Metadata` `filename`), `HEAD`, `PATCH` (`application/offset+octet-stream`; `409` offset, `412` version, `413`, `415`, `507`) and `DELETE` on an upload url, and a finished upload is stored through the content store as a `PUT` of those bytes is. A `PATCH` body cut by a `drop` rule's `after-received-bytes` keeps the bytes that arrived. Each change is a `StoreChangedEvent` of store `uploads` (`created`, `appended`, `completed`, `cancelled`, `expired`). BL-2815 adds four tus extensions, advertised in `Tus-Extension` (`creation-with-upload`: a creation body of `application/offset+octet-stream` is the first bytes, `201` with `Upload-Offset`; `creation-defer-length`: `Upload-Defer-Length: 1`, a later `PATCH` sets `Upload-Length`, `HEAD` says `Upload-Defer-Length: 1` until then; `checksum`: `Upload-Checksum: sha1 <base64>` on a `PATCH`, `400` for another algorithm or a malformed field, `460` for a mismatch with the chunk discarded, `Tus-Checksum-Algorithm: sha1`; `concatenation`: `Upload-Concat: partial` uploads are kept whole in the book and never stored, and a `final;<urls>` creation joins them into the destination file and drops them, with `concatenated` events). A login bound to a `PATCH` body and the `uploads` store operations are later tasks (BL-2814). The IETF draft at interop version 6 (draft-ietf-httpbis-resumable-upload-05; ADR-0221 Amendment 1; BL-2725) is `HttpRequestAnswerer.DraftResumableUploads.cs`: a `PUT` or `POST` with `Upload-Complete: ?0` creates a draft upload (`201`, `Location`, `Upload-Offset`, `Upload-Complete: ?0`, `Upload-Limit`; no file stored; the body is its first bytes) and, only when `Upload-Draft-Interop-Version: 6` is sent, a `104 Upload Resumption Supported` goes ahead of the `201` through `HttpAnswer.InterimResponses`; `?1` on a `PUT` is a whole upload stored as a `PUT` is, its body recorded as it arrives (`UploadRecordingBody`; ADR-0221 Amendment 3, BL-2887) so a body cut part way leaves an incomplete upload with the bytes that arrived; `?1` on a `POST` is as before. On a draft upload (or an unknown id with no `Tus-Resumable`) `HEAD` is `204` with the offset, `PATCH` of `application/partial-upload` appends (`201`; `409` with the mismatching-offset problem; `400` when `Upload-Complete` disagrees with the length) and `Upload-Complete: ?1` stores the file, `DELETE` cancels. A tus upload addressed without `Tus-Resumable` is still `412`.

Compression dictionaries (ADR-0214; BL-2669): `HttpProtocolServer.CompressionDictionaries` and `Http3ProtocolServer.CompressionDictionaries` (init-only, null for none) carry a `CompressionDictionaryRules`: up to 16 `CompressionDictionaryRule`s (a content-store path, a `match` pattern, `match-dest` destinations and an `id`; made with `CompressionDictionaryRule.TryCreate`, which gives a refusal reason for BL-2671's option). `CompressionDictionaryHandler` wraps each connection's answerer (under `AltSvcAdvertisingHandler`, `CookieHandler` and `ResponseHeaderHandler`, over the OpenID provider) and adds `Use-As-Dictionary` (an RFC 8941 Dictionary: `match`, `match-dest`, `id`) to the `200` of a `GET` or `HEAD` of a rule's path; no body changes. `CompressionDictionaryRules.FindAsync` is what BL-2670's encoder asks: it reads the request's one `Available-Dictionary` Byte Sequence of 32 bytes (a missing, malformed or repeated field names nothing and is never refused), hashes each rule's file as the store holds it now, and returns the rule whose hash, `match` (`CompressionDictionaryMatchPattern`: literals, `*` and `:name` only; the request path without its query) and `match-dest` (checked only when `Sec-Fetch-Dest` is present) fit, with that file's bytes and hash, or a `MissReason` (`hash-mismatch`, `not-matching`, `dictionary-missing`, `too-large`, `cors`) and the `Dictionary-ID` read, never checked. RFC 9842 section 9.3.3's cross-origin algorithm is `AllowsDictionaryCompression`. ADR-0214 Amendment 1 records what was read from the RFC text. The codings (BL-2670; ADR-0214 Amendment 2): `CompressionDictionaryHandler` also answers a `GET` `200` that is the whole of a content-store file of at most 4 MiB (not a range, route or stream, no `Content-Encoding`, not a dictionary's own path) as `dcz` or `dcb` when `FindAsync` finds a dictionary and `Accept-Encoding` offers one (`CompressionDictionaryCoding.Choose`: highest quality, `dcz` on a tie, `*` offers neither). `dcz` is RFC 9842 section 5's skippable frame, the hash and a `ZstdFrameEncoder` frame whose history is the dictionary; `dcb` is section 4's magic, the hash and a `BrotliCompoundDictionaryEncoder` stream whose compound dictionary is the dictionary (BL-2864). `Content-Length` is the encoded body's, the `ETag` gains `-dcz` or `-dcb`. Every `200` and `304` of a `GET` or `HEAD` under any rule's `match` gets `Vary: Accept-Encoding, Available-Dictionary` merged with an existing `Vary`; a `HEAD` of a whole file gets the coded head its `GET` would (BL-2862; ADR-0214 Amendment 4: `HttpAnswer.HeadSource`, set by the answerer for a `HEAD`, names the file) with no body. The rules are a mutable book (BL-2834; ADR-0214 Amendment 3): `Add`, `Remove`, `Reset`, `TakeSnapshot` and `ListAsync` serve the `compression_dictionaries` store of `Surl.Composition.Stores`, the constructor's rules are configuration a reset keeps, and each dictionary answer or miss `CompressionDictionaryHandler` makes is recorded with `RecordUse` (`CompressionDictionaryUse`: paths, coding, reason, `Dictionary-ID`, byte counts; newest 1,000) and told to `UseRecorded`.

OTLP receiver (ADR-0212; BL-2644): `HttpProtocolServer.OtlpReceiver` and `Http3ProtocolServer.OtlpReceiver` (init-only, null for none) carry the instance's `Surl.Otlp.OtlpReceiver` (its `IOtlpExportSink` is the `otlp` store's, BL-2645; the option that sets it is BL-2646's). With one, `HttpRequestAnswerer.Otlp.cs` answers after the login, the fault rules and the routes and before the event streams, resumable uploads, WebDAV and the content store. Only the three exact paths (`/v1/traces`, `/v1/metrics`, `/v1/logs` under the receiver's prefix; query ignored) are claimed. A `POST` has its body read through a 16 MiB `CappedCaptureStream` and handed to `OtlpReceiver.Receive` with its `Content-Type` and `Content-Encoding` (a field sent twice reads as none): `200` with the empty `Export*ServiceResponse` in the request's media type, `400` and `413` with a `google.rpc.Status` body in the request's encoding, and `415` (an unknown content type, or a `Content-Encoding` that is not `identity` or `gzip`) with ADR-0186's text. Any other method on a claimed path is `405` with `Allow: POST` (a refusal). Every other path, and every path with no receiver, is answered as before. A fault rule or a route for the path answers first, so the sink receives nothing.

DPoP (ADR-0223; BL-2740): `HttpProtocolServer.Dpop` and `Http3ProtocolServer.Dpop` (init-only, null for none) carry a `DpopRequirement` (the `Surl.Dpop` checker over the instance's replay set and policy, the `rs` nonce source when nonces are on, the bound thumbprints; the options that build it are BL-2741's). With one, `DpopAuthenticationSession` wraps the OpenID provider's session (outermost, HTTP/1.x, HTTP/2, the `h2c` upgrade and HTTP/3): `Authorization: DPoP <token>` with one valid proof is handed to the inner session as `Bearer <token>` and a live token is a login (the inner session's `LoginJudgedEvent`; a `dpop` mechanism and `DpopEvent` are BL-2823's); a Bearer token, an unknown token or a key not in `--dpop-bind` is `401` `DPoP error="invalid_token", algs="..." `, a missing or refused proof `invalid_dpop_proof`, and a proof without the current nonce `use_dpop_nonce` with `DPoP-Nonce` and `Cache-Control: no-store` (`HttpAuthenticationVerdict.ResponseFields`, added after the `WWW-Authenticate` fields). The `DPoP` request field's value is `****` in the exchange log. The `401` keeps ADR-0186's text body (ADR-0223 decision 4 said `Content-Length: 0`; see its Log). With none, nothing is wrapped and every answer is unchanged.

Privacy Pass issuer (ADR-0224; BL-2748): `HttpProtocolServer.PrivacyPassIssuer` and `Http3ProtocolServer.PrivacyPassIssuer` (init-only, null for none) carry a `PrivacyPassIssuerEndpoint` (a `Surl.PrivacyPass` `TokenIssuer` and the request path, default `/privacy-pass/token-request`; the options that build it are BL-2750's). With one, `PrivacyPassDirectoryHandler` answers `GET` and `HEAD` of `/.well-known/private-token-issuer-directory` (`application/private-token-issuer-directory`, `Cache-Control: max-age=86400`) before the login, after a fault rule's chosen error, and any other method is `405` with `Allow: GET, HEAD`. `HttpRequestAnswerer.PrivacyPass.cs` answers the request path after the login, the fault rules and the routes: a `POST` of `application/private-token-request` (and an `Accept` that admits `application/private-token-response`) with a 259-byte `TokenRequest` is `200` `application/private-token-response` with `Cache-Control: no-store`; another media type is `415`, an issuance refusal `422`, a body over 1 KiB `413`, another method `405` with `Allow: POST`, and a blind signature that fails the RSA check `500` with the text `issuance failed`. Each refusal's text is fixed. Each answer publishes one `PrivacyPassEvent` (BL-2810): `TokenIssued`, or `IssuanceRefused` with `unsupported-media-type`, `truncated-request`, `unsupported-type`, `unknown-key-id`, `out-of-range` or `too-large`; a `405`, an unreadable body and the `500` publish none. With none, every answer is unchanged.

Token type 1 (BL-2812): `PrivacyPassIssuerEndpoint` takes a `TokenIssuer?` and a `VoprfTokenIssuer?` (both null is an `ArgumentException`) and dispatches a POST by the request's two-byte `token_type`; `PrivacyPassOriginRequirement` takes a `TokenKey?` and a `VoprfIssuerKey?`, sends one challenge per served type (type 2 first, one ChallengeSent event each) and judges a token by its type. Issuance refusals stay 422. Privacy Pass origin (ADR-0224; BL-2749): `HttpProtocolServer.PrivacyPassOrigin` and `Http3ProtocolServer.PrivacyPassOrigin` (init-only, null for none) carry a `PrivacyPassOriginRequirement` (the one trusted `TokenKey`, one to 64 chosen paths - one ending in `/` covers everything beneath it, any other is exact - an optional `issuer_name` and the instance's `PrivacyPassSpentTokens`; the options that build it are BL-2750's). With one, `PrivacyPassOriginHandler` wraps each connection's handler outside `PrivacyPassDirectoryHandler` and under the compression, cookie and response-field handlers (HTTP/1.x, HTTP/2 streams, the `h2c` upgrade and HTTP/3 streams): a request for a chosen path (query ignored) goes to `HttpRequestAnswerer.PrivacyPassOrigin.cs`, which is the answer order: a fault rule's chosen error first (so `error;path=` answers in place of the challenge and spends no token), then the token, then, only for an accepted token, everything past the faults (upload limit, routes, event streams, WebDAV, content store) as an anonymous caller. The login is never asked on a chosen path (a token replaces it), so a route or `--add-header` rule cannot answer a chosen path without a token. The `401` is `WWW-Authenticate: PrivateToken challenge="<padded base64url>", token-key="<padded base64url>"` (RFC 9577 section 2.1.2; `PrivateTokenHeaders.FormatChallenge`) with `Cache-Control: no-store` and the fixed text `private token required`, the same for no credential, another scheme and every refusal; the challenge is `TokenChallengeBuilder`'s function of the request (`issuer_name` the configured name or the `Host` authority, `redemption_context` the SHA-256 of the path, `origin_info` the `Host` authority with its port; HTTP/2 and HTTP/3 use `:authority`), so a token for one path is the wrong challenge at another. A token is judged `malformed`, `wrong-type`, `unknown-key`, `wrong-challenge`, `bad-signature`, then `already-spent`; the nonce is written to the spent set only when every check passed, as one step, so a refused token does not burn it, and a valid token met at the set's 100,000 cap is `503` `private token memory full` and not served. A request with no usable host is `400`. Each decision is one exchange-log note (`Privacy Pass challenge sent`, `token accepted`, `token refused (<reason>)`) that never holds the token; each decision is also one `PrivacyPassEvent` (`ChallengeSent`; `TokenAccepted`; `TokenRefused` with the reason above or `memory-full`; exchange ID, path without query and the public key ID, never a nonce, token or signature), and an accepted token one `StoreChangedEvent` (store `privacy_pass`, `Written`, named `spent/<count>`); a `400` for no host, a fault rule's chosen error and a `405` publish none. `PrivacyPassSpentTokens.Forget` and `.Replace` serve the `privacy_pass` store of `Surl.Composition` (BL-2810). `Authorization: PrivateToken` is `****` after its scheme word in the HTTP/1.x log and withheld whole in HTTP/2 and HTTP/3 dumps, as `Bearer` is (ADR-0182). With none, every answer is unchanged.

Oblivious HTTP gateway (ADR-0215; BL-2679): `HttpProtocolServer.ObliviousGateway` and `Http3ProtocolServer.ObliviousGateway` (init-only, null for none) carry an `ObliviousGatewayEndpoint` (a `Surl.ObliviousHttp` `OhttpGatewayKey`, an `IOhttpRandom` for response nonces and the gateway path; the options that build it are BL-2681's). With one, `ObliviousGatewayHandler` is the OUTERMOST handler of each connection (HTTP/1.x, HTTP/2 streams, the `h2c` upgrade and HTTP/3 streams, outside `ResponseHeaderHandler`): a request for the gateway path or `/.well-known/ohttp-gateway` (RFC 9540 section 5; both are gateway resources) is anonymous, is answered first by a fault rule's chosen error, and otherwise by `HttpRequestAnswerer.Oblivious.cs`: `GET`/`HEAD` is `200` `application/ohttp-keys`, another method `405` with `Allow: GET, HEAD, POST`, and a `POST` of `message/ohttp-req` is read through a 1 MiB cap and opened. The inner request (`ObliviousInnerExchange.RequestOf`, its body a `BufferedRequestBody`) is answered by the whole inner chain, so files, routes, logins, faults, cookies and response fields apply; its answer (body collected up to 1 MiB; an answer that is not 200 to 599, is larger, never ends or holds what Binary HTTP cannot carry becomes an encapsulated `502` `bad gateway`; an inner `Expect: 100-continue` an encapsulated `417`; connection fields are dropped) is sealed and sent as outer `200` `message/ohttp-res`. A drop fault on the inner path drops the outer exchange. One `ObliviousRequestEvent` follows each inner answer (inner scheme, method, authority, path without its query, status; no field, body or key). Before the seal the answers are plain (RFC 9458 section 5.2): `415` media type, `413` too large, `400` body, `422` with `application/problem+json` (RFC 9458 section 5.3's `ohttp-key` type and a fixed title) for an unknown key id, an unsupported suite, a truncated or unopenable message. A request that opens but holds malformed Binary HTTP is an outer `200` `message/ohttp-res` holding an encapsulated `400` `bad request`, one past the Binary HTTP limits an encapsulated `413` (RFC 9458 section 5.2; BL-2874; no `ObliviousRequestEvent`). With none, every answer is unchanged.

Oblivious HTTP relay (ADR-0215 decision 4; BL-2680): `HttpProtocolServer.ObliviousRelays` (init-only, null or empty for none; HTTP/1.x, HTTP/2 streams, the `h2c` upgrade and HTTP/3) carries `ObliviousRelayEndpoint`s (relay path, gateway host, port and path, an `IOriginConnector` - or, for an `https` gateway (BL-2785; ADR-0215 Amendment 2), an `IOriginTlsConnector` and `verifyCertificate`, default `true`, the gateway host being the name the certificate must carry, a failed handshake `502` `bad gateway`, `Host` omitting port 443 - a gateway timeout of 10 seconds by default; the options that build them are BL-2681's, which must also refuse a relay path equal to the gateway path). `ObliviousRelayHandler` is outermost, outside the gateway handler: a request for a relay path is anonymous, answered first by a fault rule's chosen error, and otherwise by `HttpRequestAnswerer.ObliviousRelay.cs`. Only a `POST` of `message/ohttp-req` is forwarded (`415` otherwise, `405` with `Allow: POST` for another method, `413` past 1 MiB), through the connector as an HTTP/1.1 `POST` with exactly `Host`, `Content-Type`, `Content-Length`, `Connection: close` and `Accept: message/ohttp-res`: no client address or field, no `Via`, no `Forwarded`. The gateway's answer returns with its status, its `Content-Type` and its body (de-chunked) and no other gateway field; only a `200` has a reason phrase. A connector failure, or a reply that is not whole or is past the limit, is `502` with the text `bad gateway`; a connection or reply that outlasts the timeout on the injected `TimeProvider` is `504` with `gateway timeout`. The relay publishes no event of its own.

Client hints (ADR-0226; BL-2773): HttpProtocolServer.ClientHintHeaders and ClientHintVariants (and the same two on Http3ProtocolServer; init-only, null for none; the options that build them are BL-2774's) carry a ClientHintHeaderRules (`--accept-ch` and `--critical-ch` items) and a ClientHintVariantRules (`--vary` rules). ClientHintHandler (made by ClientHintHandler.Wrap, which returns the handler itself when both are null) is outside ResponseHeaderHandler for HTTP/1.x, HTTP/2, the `h2c` upgrade and HTTP/3: it adds one merged `Accept-CH` and one `Critical-CH` line to every answer for a path a pattern matches, and `Vary` (naming every matching rule's field and each critical hint, merged into an existing `Vary`, `Vary: *` left alone) to `200`, `206` and `304` answers to `GET` and `HEAD`. HttpRequestAnswerer.PathToServe (the content-store step, so after the login, faults and routes) asks ClientHintVariantRules.Choose for the first rule in the order given whose path pattern matches and whose field is present with a value matching by the `*` glob, serves its file (a missing one answers `404`), and publishes one ClientHintRuleAppliedEvent per `GET`/`HEAD` to a path a rule's pattern matches (rule   when none chose). Conditions, ranges and the `ETag` are those of the chosen file. With neither set every answer is unchanged.
