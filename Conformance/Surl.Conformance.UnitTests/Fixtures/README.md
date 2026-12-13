# OAuth 2.0 request fixtures (BL-2631)

Requests recorded from upstream curl 8.21.0, the win-x64 build pinned in `UpstreamCurlBuilds.json`
(SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`), with `Record-CurlExchange.ps1`,
on 2026-12-11. Never from the Curl port (ADR-0003). Each folder holds the recorder's four files; every case exited 0.
The canned answer was `HTTP/1.1 200 OK` with a two-byte JSON body. The files are embedded resources of
`Surl.Conformance.UnitTests`; `.gitattributes` keeps git from rewriting their CRLF line endings.

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `oauth2-token-basic` | `-sS -u app:s3cret -d grant_type=client_credentials <url>/oauth2/token` | `POST`, `Authorization: Basic YXBwOnMzY3JldA==`, `Content-Type: application/x-www-form-urlencoded`, body `grant_type=client_credentials` |
| `oauth2-token-body` | `-sS -d grant_type=client_credentials -d client_id=app -d client_secret=s3cret <url>/oauth2/token` | `POST`, no `Authorization`, the same content type, body `grant_type=client_credentials&client_id=app&client_secret=s3cret` |
| `oauth2-bearer-call` | `-sS --oauth2-bearer tok-0123456789_abc-DEF <url>/hello.txt` | `GET`, `Authorization: Bearer tok-0123456789_abc-DEF` |

The `Host` field names the recorder's port; the test replaces it with surl's.

## HTTP/1.1 interim response fixtures (BL-2824)

Recorded on 2026-12-11 from the same pinned build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`)
with `Record-CurlExchange.ps1 -Port 18124 -InterimResponse ... -Response ... -CurlArgs -sS,-i,http://127.0.0.1:18124/`.
The recorder sends the `-InterimResponse` text once the request head has arrived, then `-Response`. Both cases:
`-Response 'HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\nhello'`; curl exited 0 with an empty `stderr.txt`, sent
`GET /` with `Host`, `User-Agent: curl/8.21.0` and `Accept: */*`, and with `-i` printed every interim head byte for byte
as fed, then the final head and `hello`. Nothing differed from what `Http1AnswerWriter` writes. The bytes
`Http1AnswerWriterTests` pins are these `-InterimResponse` texts (`\r\n` escapes as the recorder reads them):

| Folder | `-InterimResponse` |
| --- | --- |
| `http1-interim-104` | `HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\n` |
| `http1-interim-103-104` | `HTTP/1.1 103 Early Hints\r\nLink: </style.css>; rel=preload\r\n\r\n` then the `104` text above |

## WebDAV request fixtures (BL-2656)

Recorded the same way on 2026-12-11 from the same pinned build; every case exited 0 and the canned answer was an empty `200`.
Each request is sent to `http://127.0.0.1:<port>/` with `-sS -X <method>`; `<body>` is `<?xml version="1.0" encoding="utf-8"?><propfind xmlns="DAV:"><allprop/></propfind>`.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `webdav-propfind-depth0-empty` | `-X PROPFIND -H "Depth: 0"` | `PROPFIND /`, `Depth: 0`, no body |
| `webdav-propfind-depth1-empty` | `-X PROPFIND -H "Depth: 1"` | `PROPFIND /`, `Depth: 1`, no body |
| `webdav-propfind-depth0-allprop` | `-H "Depth: 0" -H "Content-Type: application/xml" --data <body>` | `Depth: 0`, `Content-Length: 82`, the body |
| `webdav-propfind-depth1-allprop` | `-H "Depth: 1" -H "Content-Type: application/xml" --data <body>` | `Depth: 1`, `Content-Length: 82`, the body |
| `webdav-propfind-no-depth` | `-X PROPFIND` | `PROPFIND /`, no `Depth` field |
| `webdav-options` | `-X OPTIONS` | `OPTIONS /` |
## OpenID Connect request fixtures (BL-2640)

Recorded the same way on 2026-12-12 from the same pinned build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`); every case exited 0 and the canned answer was `HTTP/1.1 200 OK` with a two-byte JSON body.
`UpstreamCurlRunsOpenIdConnectFlowsAgainstSurlTests` checks that curl sends these bytes again, with the host and the issued code, device code or refresh token replaced.

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `oidc-authorize-basic` | `-sS -D - -o NUL -u alice:pw <url>/oauth2/authorize?response_type=code&...` | `GET` with the query as given, `Authorization: Basic YWxpY2U6cHc=` |
| `oidc-code-exchange` | `-sS -d grant_type=authorization_code -d client_id=pub -d code=... -d redirect_uri=... -d code_verifier=...` | `POST /oauth2/token`, form content type, the five fields in order |
| `oidc-device-authorization` | `-sS -d client_id=pub -d scope=openid <url>/oauth2/device` | `POST /oauth2/device`, body `client_id=pub&scope=openid` |
| `oidc-device-poll` | `-sS -d grant_type=urn:ietf:params:oauth:grant-type:device_code -d client_id=pub -d device_code=...` | `POST /oauth2/token`; curl does not encode the colons of the grant type |
| `oidc-refresh` | `-sS -d grant_type=refresh_token -d client_id=pub -d refresh_token=...` | `POST /oauth2/token`, three fields |

## Oblivious DoH request fixtures (BL-2806)

Recorded the same way on 2026-12-12 from the same pinned build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`); both cases exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Upstream curl has no Oblivious DoH option; it can only fetch the configs and post bytes a test made. `UpstreamCurlFetchesSurlObliviousDohConfigsTests` checks that curl sends these heads again, with the host and the content length replaced.

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `odoh-configs-get` | `-sS -o NUL http://127.0.0.1:<port>/.well-known/odohconfigs` | `GET /.well-known/odohconfigs`, `Host`, `User-Agent: curl/8.21.0`, `Accept: */*`, no body |
| `odoh-query-post` | `-sS -o NUL -H "Content-Type: application/oblivious-dns-message" --data-binary @query.bin http://127.0.0.1:<port>/dns-query` | `POST /dns-query`, the same three fields, `Content-Type: application/oblivious-dns-message`, `Content-Length: 64`, the 64 bytes `00` to `3F` of `query.bin` unchanged |

## Privacy Pass request fixtures (BL-2753)

Recorded with `Record-CurlExchange.ps1` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Upstream curl has no Privacy Pass option; it can only fetch the challenge and the directory and carry bytes a test made. `UpstreamCurlRedeemsAPrivateTokenAtSurlTests` checks curl sends these heads again, with the host, the token and the body's bytes set aside (the body of `privacy-pass-token-request` is 259 bytes, `0x0002` then `A`s).

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `privacy-pass-challenge-get` | `-sS --http1.1 -i <url>/secret` | `GET /secret`, `User-Agent: curl/8.21.0`, `Accept: */*` |
| `privacy-pass-directory-get` | `-sS --http1.1 -i <url>/.well-known/private-token-issuer-directory` | the same head for the directory path |
| `privacy-pass-token-request` | `-sS --http1.1 -i -H "Content-Type: application/private-token-request" --data-binary @request.bin <url>/privacy-pass/token-request` | `POST`, the media type as given, `Content-Length: 259`, no `Expect` |
| `privacy-pass-redeem` | `-sS --http1.1 -i -H "Authorization: PrivateToken token=TOKENVALUE" <url>/secret` | `GET /secret` with the `Authorization` field as given, last |

Token type 1 (BL-2812) adds one: the challenge, directory and redemption requests are the same bytes as above, so `UpstreamCurlRedeemsAType1TokenAtSurlTests` pins only the token request. Recorded with `Record-CurlExchange.ps1 -Port 18754` on 2026-12-12 from the same build (exit 0, empty `stderr.txt`, empty `200`); the body is 52 bytes, `0x0001` then `A`s.

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `privacy-pass-token-request-type1` | `-sS --http1.1 -i -H "Content-Type: application/private-token-request" --data-binary @request.bin <url>/privacy-pass/token-request` | the same `POST` head as `privacy-pass-token-request` with `Content-Length: 52` |

## WebDAV write and lock request fixtures (BL-2662)

Recorded with `Record-CurlExchange.ps1 -Port 18140` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Every case used `-sS -i --http1.1` and URLs under `http://127.0.0.1:18140/docs/`. `UpstreamCurlWritesAWebDavFolderOnSurlTests` replays each request with `127.0.0.1:18140` and the lock token `opaquelocktoken:00000000-0000-0000-0000-000000000001` replaced by the one surl issued.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `webdav-mkcol` | `-X MKCOL /docs/` | `MKCOL /docs/`, no body |
| `webdav-put` | `-T body.txt /docs/a.txt` | `PUT /docs/a.txt`, `Content-Length: 15`, the 15 bytes |
| `webdav-copy` | `-X COPY -H "Destination: <url>/docs/b.txt" -H "Overwrite: F"` | `COPY /docs/a.txt`, `Destination`, `Overwrite` as given |
| `webdav-move` | `-X MOVE -H "Destination: <url>/docs/c.txt"` | `MOVE /docs/b.txt`, `Destination` |
| `webdav-proppatch` | `-X PROPPATCH -H "Content-Type: application/xml" --data-binary @proppatch.xml` | `PROPPATCH`, the `propertyupdate` body |
| `webdav-lock` | `-X LOCK -H "Depth: 0" -H "Timeout: Second-600" -H "Content-Type: application/xml" --data-binary @lock.xml` | `LOCK`, `Content-Length: 155`, the `lockinfo` body |
| `webdav-put-locked` | `-T body.txt` | as `webdav-put` |
| `webdav-put-with-if` | `-H "If: (<opaquelocktoken:...0001>)" -T body.txt` | `PUT` with the `If` field before `Content-Length` |
| `webdav-unlock` | `-X UNLOCK -H "Lock-Token: <opaquelocktoken:...0001>"` | `UNLOCK`, `Lock-Token` |
| `webdav-delete` | `-X DELETE` | `DELETE /docs/a.txt`, no body |

## Oblivious HTTP gateway and relay request fixtures (BL-2784)

Recorded with `Record-CurlExchange.ps1 -Port 18150` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Every case used `-sS --http1.1 -o NUL`. Upstream curl has no Oblivious HTTP client and cannot encapsulate; it can only fetch the key configuration and carry bytes a test made. `UpstreamCurlOhttpTests` checks curl sends these requests again (host and content length replaced) and replays them over a socket. The recorded POST body is the 100 bytes `00` to `63`; the test sends a request it sealed itself.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `ohttp-keys-get` | `http://127.0.0.1:18150/gateway` | `GET /gateway`, `Host`, `User-Agent: curl/8.21.0`, `Accept: */*`, no body |
| `ohttp-keys-well-known-get` | `http://127.0.0.1:18150/.well-known/ohttp-gateway` | the same head for the well-known path |
| `ohttp-relay-post` | `-H "Content-Type: message/ohttp-req" --data-binary @request.bin http://127.0.0.1:18150/relay` | `POST /relay`, the same three fields, `Content-Type: message/ohttp-req`, `Content-Length: 100`, no `Expect`, the body unchanged |

## Compression dictionary request fixtures (BL-2674)

Recorded with `Record-CurlExchange.ps1 -Port 18160` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Every case used `-sS --http1.1 -D - -o NUL`. Upstream curl has no dictionary option and does not decode `dcb` or `dcz`; it can only fetch the dictionary, send `Available-Dictionary` and `Accept-Encoding` with `-H`, and write the encoded body as it came. `UpstreamCurlFetchesDictionaryCompressedAnswersFromSurlTests` checks curl sends these requests again (host and the hash replaced; the recorded hash is the 32 bytes `01` to `20`) and replays them over a socket.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `dictionary-get` | `http://127.0.0.1:18160/site.dict` | `GET /site.dict`, `Host`, `User-Agent: curl/8.21.0`, `Accept: */*` |
| `dictionary-dcb-get` | `-H "Available-Dictionary: :<base64>:" -H "Accept-Encoding: dcb" http://127.0.0.1:18160/pages/a.html` | `GET /pages/a.html`, the same three fields, then `Available-Dictionary` and `Accept-Encoding: dcb` as given, in that order |
| `dictionary-dcz-get` | the same with `Accept-Encoding: dcz` | as `dictionary-dcb-get` with `dcz` |
## OTLP/HTTP export request fixtures (BL-2649)

Recorded with `Record-CurlExchange.ps1 -Port 18170` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Every case used `-sS --http1.1 -o NUL` and a URL under `http://127.0.0.1:18170/`. Upstream curl has no telemetry option; it can only carry bytes a test made. `UpstreamCurlExportsTelemetryToSurlTests` checks curl sends these requests again (only the port replaced, body included) and replays the recorded bytes whole over a socket. The JSON bodies are exports written from the OTLP JSON mapping and `opentelemetry-proto` (they were re-recorded on 2026-12-12, BL-2903, after the first recording held a double-brace typo; the truncated protobuf was re-recorded too, as it was cut 5 bytes short, not 6); each decodes as an OTLP export request, and the gzip body inflates to the trace JSON.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `otlp-json-trace-post` | `--json @trace.json /v1/traces` | `POST /v1/traces`, `Host`, `User-Agent: curl/8.21.0`, then `Content-Type: application/json`, `Accept: application/json`, `Content-Length` (`--json` sets all three, and no `Accept: */*`) |
| `otlp-json-metrics-post` | `--json @metrics.json /v1/metrics` | the same head for `/v1/metrics` |
| `otlp-json-logs-post` | `--json @logs.json /v1/logs` | the same head for `/v1/logs` |
| `otlp-protobuf-trace-post` | `-H "Content-Type: application/x-protobuf" --data-binary @trace.pb /v1/traces` | `POST`, `User-Agent`, `Accept: */*`, `Content-Type: application/x-protobuf`, `Content-Length: 151`, the bytes unchanged |
| `otlp-protobuf-truncated-post` | the same with the file cut 6 bytes short | the same head, the truncated bytes |
| `otlp-text-plain-post` | `-H "Content-Type: text/plain" --data-binary @plain.txt /v1/traces` | `POST`, `Accept: */*`, `Content-Type: text/plain`, `Content-Length: 13` |
| `otlp-gzip-post` | `-H "Content-Type: application/json" -H "Content-Encoding: gzip" --data-binary @trace.json.gz /v1/traces` | `Content-Type`, then `Content-Encoding: gzip` as given, then `Content-Length`; the gzip bytes unchanged |

## Resumable upload request fixtures (BL-2729)

Recorded with `Record-CurlExchange.ps1 -Port 18180` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt` and the canned answer was an empty `200`.
Every case used `-sS --http1.1 -o NUL` and a URL under `http://127.0.0.1:18180/`. Upstream curl 8.21.0 has no resumable-upload option; it sends every request by hand. `UpstreamCurlResumesAnUploadToSurlTests` checks curl sends these requests again (only the port and the upload URL `/.surl-uploads/0123456789abcdef0123456789abcdef` replaced) and replays the recorded bytes whole over a socket. The part files were `0123456789` (10 bytes), `0123` and `456789`, with no line ending.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `upload-tus-options` | `-X OPTIONS /tus.bin` | `OPTIONS /tus.bin`, `Host`, `User-Agent: curl/8.21.0`, `Accept: */*` |
| `upload-tus-create-post` | `-X POST -H "Tus-Resumable: 1.0.0" -H "Upload-Length: 10" /tus.bin` | `POST`, the same three fields, `Tus-Resumable`, `Upload-Length`; no body and no `Content-Length` |
| `upload-tus-head` | `-I -H "Tus-Resumable: 1.0.0" <upload URL>` | `HEAD`, the three fields, `Tus-Resumable` |
| `upload-tus-patch-whole` | `-X PATCH -H "Tus-Resumable: 1.0.0" -H "Content-Type: application/offset+octet-stream" -H "Upload-Offset: 0" --data-binary @whole.bin <upload URL>` | `PATCH`, `Tus-Resumable`, `Content-Type`, `Upload-Offset: 0`, `Content-Length: 10`, the 10 bytes |
| `upload-tus-patch-resume` | the same with `Upload-Offset: 4` and `@rest.bin` | `Upload-Offset: 4`, `Content-Length: 6`, `456789` |
| `upload-draft-create-put` | `-X PUT -H "Upload-Draft-Interop-Version: 6" -H "Upload-Complete: ?0" -H "Upload-Length: 10" --data-binary @first.bin /draft.bin` | `PUT /draft.bin`, the three fields, the three headers in that order, `Content-Length: 4`, `Content-Type: application/x-www-form-urlencoded` (curl's `--data-binary` default), `0123` |
| `upload-draft-head` | `-I -H "Upload-Draft-Interop-Version: 6" <upload URL>` | `HEAD`, the three fields, `Upload-Draft-Interop-Version: 6` |
| `upload-draft-patch-complete` | `-X PATCH -H "Upload-Draft-Interop-Version: 6" -H "Content-Type: application/partial-upload" -H "Upload-Offset: 4" -H "Upload-Complete: ?1" --data-binary @rest.bin <upload URL>` | the headers as given, `Content-Length: 6`, `456789` |

Measured against a live `surl --allow-uploads --resumable-uploads` (not part of the recordings): curl exits 56 on the `PATCH` the `drop;after-received-bytes=4;command=PATCH` fault cuts.

## WebSocket subprotocol upgrade request fixtures (BL-2771)

Recorded with `Record-CurlExchange.ps1 -Port 18770` to `18773 -Raw` on 2026-12-12 from the pinned reference build (SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0); each exited 0 with an empty `stderr.txt`, and the canned answer was a `101` (naming `v12.stomp` for the two that offered it; with `Sec-WebSocket-Accept` computed by the recorder) then a CLOSE frame. `request.bin` is `GET / HTTP/1.1` with `Host`, `User-Agent: curl/8.21.0`, `Accept: */*`, `Upgrade: websocket`, `Sec-WebSocket-Version: 13`, `Sec-WebSocket-Key`, [`Sec-WebSocket-Protocol`,] `Connection: Upgrade`. curl adds `Sec-WebSocket-Protocol` only when given `-H`. `UpstreamCurlNegotiatesAWebSocketSubprotocolWithSurlTests` checks curl sends these requests again (only the port and `Sec-WebSocket-Key` replaced) and replays them whole over a socket against `surl --ws-subprotocol`.

| Fixture | curl arguments | `Sec-WebSocket-Protocol` in the request |
|---|---|---|
| `ws-subprotocol-offer-one` | `-sS -H "Sec-WebSocket-Protocol: v12.stomp" ws://...` | `v12.stomp` |
| `ws-subprotocol-offer-two` | `-sS -H "Sec-WebSocket-Protocol: mqtt, v12.stomp" ws://...` | `mqtt, v12.stomp` |
| `ws-subprotocol-offer-none` | `-sS ws://...` | none |
| `ws-subprotocol-offer-unserved` | `-sS -H "Sec-WebSocket-Protocol: mqtt" ws://...` | `mqtt` |
