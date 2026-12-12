# ADR-0215 — The Oblivious HTTP relay and gateway the HTTP server hosts

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2675, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3, [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md)
  (decision 6: keys and nonces are never seeded from `IIdentifierRandom`),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (a new event kind),
  [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md),
  [ADR-0088](ADR-0088-how-surl-serves-the-http-connect-proxy-and-the-https-proxy.md) (`IOriginConnector`),
  [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) and [ADR-0211](ADR-0211-the-oauth-2-0-and-openid-connect-provider.md)
  (the decorator model and the seed opt-in this ADR follows).
- **Amends:** ADR-0002 decision 3's table (three rows and one reference; see decision 1).
- **Acted on by:** BL-2676 (HPKE), BL-2677 (Binary HTTP), BL-2678 (key configuration and encapsulation), BL-2679 (the
  gateway), BL-2680 (the relay), BL-2681 (options), BL-2682 (`Surl.Api` and `surl-mcp`), BL-2683 (`--aihelp`), and the two
  tasks this ADR files (an upstream curl pin and an `https` gateway URL).
- **Oracle:** the specifications, kind A under ADR-0210: RFC 9458 (sections 3, 4, 5, 6 and Appendix A), RFC 9292 (sections 3
  and 5), RFC 9180 (sections 4, 5, 6 and Appendix A.1.1 and A.2.1), RFC 9540 (gateway key discovery). Section numbers were read
  on 2026-12-11 from the RFC text: 3.1 key configuration encoding, 3.2 its media type, 4.1 to 4.4 formats and encapsulation,
  4.5 media types, 5 HTTP usage, 5.2 errors, 5.3 signalling key problems, 6.2 relay responsibilities, 6.4 key management, 9
  media types, Appendix A the complete example. Pinned upstream curl 8.21.0's `--help all` (reference build in
  `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no OHTTP option and cannot encapsulate. It can
  still send every request a client sends the gateway or relay once a test has sealed it: `curl -o keys.bin <url>` reads the
  key configuration, and `curl -H 'Content-Type: message/ohttp-req' --data-binary @request.bin <url>` posts a sealed request.
  Those two are measured with `Record-CurlExchange.ps1` before any byte is pinned (the pin task of decision 9). This ADR pins
  no byte `surl` sends beyond what the RFCs fix. The Curl port's OHTTP client is named in prose only and is never a client
  (ADR-0210 decision 2, kind A).

## Context

The book's `ohttp-relay-send-a-request-through-oblivious-http` recipe, with its C# twin ("the relay and gateway as
`Surl.Api` listeners in process, in front of the `Surl.Api` target") and its agent twin (as `surl-mcp` listeners), wants a
relay and a gateway so a client's request reaches a target while the relay sees only ciphertext and the gateway never sees
the client's address. Read from source on 2026-12-11:

- The HTTP server decorates `IHttpRequestHandler` (`Surl.HttpServing`) once for HTTP/1.x and HTTP/2 and once in
  `Http3ApplicationProtocol` (ADR-0189, ADR-0209, ADR-0211), so a handler added there reaches all three versions.
- `IOriginConnector` (`Surl.Protocol.Abstractions`) opens a plain connection by host and port; only `Surl.Networking`
  implements it over sockets, and `InMemoryOriginConnector` fakes it. `Surl.Networking` also has a TLS client connection, which
  the connector contract does not expose.
- `Surl.Cryptography.Curve25519.UnitLibrary` is hand-built X25519 (ADR-0048). `Surl.Cryptography.ChaCha20` and `Poly1305` exist.
  The BCL has `AesGcm`, `HKDF` and `HMACSHA256`.
- RFC 9458 Appendix A's key configuration is `01 0020 <32-byte public key> 0008 0001 0001 0001 0003`: key id 1, KEM
  `0x0020` (DHKEM X25519, HKDF-SHA256), then two suites, KDF `0x0001` with AEAD `0x0001` (AES-128-GCM) and `0x0003`
  (ChaCha20-Poly1305). A gateway that reproduces the appendix therefore advertises both AEADs, so HPKE must open both.
- RFC 9458 section 5.2: an error before the protection is removed is a plain 4xx with no encapsulation; section 6.4 names `422`
  for an unknown key id or a failed decryption; section 5.3 shows a `400` `application/problem+json` for a key problem.

## Decision

### 1. Placement (kind A, two horizontal libraries)

- `Cryptography/Surl.Cryptography.Hpke.UnitLibrary` and `.UnitTests` (BL-2676): RFC 9180 base mode for DHKEM(X25519,
  HKDF-SHA256), HKDF-SHA256 and the AEADs AES-128-GCM (BCL `AesGcm`) and ChaCha20-Poly1305 (the hand-built libraries). HKDF is
  the BCL's `HKDF`. It covers the receiver (`SetupBaseR`, `Open`, `Export`) and the sender's side for tests and for the
  encapsulating client. It references `Surl.Cryptography.Curve25519.UnitLibrary`, `Surl.Cryptography.ChaCha20.UnitLibrary` and
  `Surl.Cryptography.Poly1305.UnitLibrary`, and nothing else. The test vectors are RFC 9180 A.1.1 (AES-128-GCM) and A.2.1
  (ChaCha20-Poly1305), copied from the RFC. ODoH (item 15) will reuse it.
- `Protocols/Http/Surl.ObliviousHttp.UnitLibrary` and `.UnitTests` (BL-2677 onward): Binary HTTP request and response codecs
  (RFC 9292, known and indeterminate length), the key configuration, request opening and response sealing (RFC 9458). It has no
  socket, no `HttpRequest` and no `HttpAnswer`; it references `Surl.Cryptography.Hpke.UnitLibrary` only, and the HTTP server
  maps its Binary HTTP types to `HttpRequest` and `HttpAnswer`. It is not an extended server and has no scheme.
- ADR-0002's table gains both rows, and `Surl.Protocol.Http.UnitLibrary` may reference both (its isolation row, BL-2678 and
  BL-2679). `ProtocolIsolationTests` follows. No other protocol server references either library.
- ADR-0210 decision 3's "planning names" list said `Surl.Cryptography.Hpke` and `Surl.ObliviousHttp`; they are as named.

### 2. The suite and the key configuration

- One gateway key per instance: X25519, key id `1`, advertised with KDF HKDF-SHA256 and both AEADs, so the configuration is
  byte for byte Appendix A's shape. A client may seal with either AEAD. Another KEM or KDF is refused as an unsupported suite
  (decision 5).
- The key configuration is served as `application/ohttp-keys` (RFC 9458 section 3.2, a serialized collection of the one
  configuration, its length-prefixed form) on `GET` of the gateway path and on `GET /.well-known/ohttp-gateway` (RFC 9540's
  discovery path; BL-2679 reads RFC 9540's text when it builds this and corrects the path in its Log if the section differs).
  A test reads it back with `curl -o keys.bin`, or in process with `Surl.ObliviousHttp`'s key configuration reader. `HEAD` is
  answered as `GET` without a body; any other method on the path is `405` with `Allow: GET, HEAD, POST` on the gateway path.
- Where the key comes from, in order: `--ohttp-key <file>` (a file of one X25519 private key as 64 hexadecimal digits, optional
  surrounding whitespace; a different length or a non-hex byte is `SurlExitCode.CouldNotReadFile`-class refusal at start naming
  the file and never its content), otherwise a key made from `RandomNumberGenerator` (default), otherwise, with `--ohttp-seed`,
  a key derived from the seed (decision 8). The public key is derived with `X25519` from `Surl.Cryptography.Curve25519`.

### 3. The gateway

- Option `--ohttp-gateway <path>`, one per instance, a path starting with `/` (no query, no `..`). It makes the HTTP server a
  gateway whose resource is `<path>`, with its key configuration (decision 2).
- A `POST` of `Content-Type: message/ohttp-req` at the path is opened (RFC 9458 section 4.3), its Binary HTTP request is decoded
  (RFC 9292), and the inner request is answered by the **same instance's** HTTP answerer: the target is co-located, as RFC 9458
  section 6.10 allows. The path, method and fields of the inner request go through the same decorator chain as a request that
  arrived on a socket, so served files, `--route` answers (ADR-0201), `--add-header` fields (ADR-0209), cookies, the OAuth 2.0
  provider's paths (ADR-0211), logins and faults all apply to it. The inner `Authorization` field is what the login judges; the
  outer `POST` is anonymous, like the OAuth token endpoint, because the relay forwards no credentials. A fault rule on the
  gateway path (`delay`, `drop`, `error` with `path=`) applies to the outer exchange first.
- The inner authority and scheme are recorded but not checked: the gateway never connects out, so nothing widens, and a test's
  inner `https://example.test/hello.txt` is answered from this instance's `/hello.txt`. An inner request that would leave the
  instance does not exist (no proxying).
- The answer is sealed (RFC 9458 section 4.4) and sent as `200` with `Content-Type: message/ohttp-res`. The inner status is
  inside the encapsulation, so an inner `401` or `404` is still outer `200`.
- A request that cannot be answered inside the encapsulation is a plain answer (RFC 9458 section 5.2), with a fixed text and a
  `Content-Type: application/problem+json` body where the RFC shows one: wrong media type `415`; a message shorter than the
  header, an unknown key id, a KEM, KDF or AEAD the key configuration does not list, or an open that fails (wrong key, tampered
  bytes) `422` (section 6.4). An encapsulated request body over 1 MiB is a plain `413`. The text never
  echoes key material, the message or the failure's cause (NFR-019: no exception text).
- Amended by BL-2874 (2026-12-12): once HPKE has opened the request, the encapsulation is removed, and RFC 9458 section 5.2 says
  "Errors detected by the Oblivious Gateway Resource after successfully removing encapsulation and errors detected by the Target
  Resource MUST be sent in an Encapsulated Response. This might be because the Encapsulated Request is malformed ... the Oblivious
  Gateway Resource can generate a response with an appropriate error status code (such as 400 (Bad Request) ...). This response is
  encapsulated in the same way as a successful response." So a Binary HTTP request that does not decode is an outer `200`
  `message/ohttp-res` holding an encapsulated `400` (text `bad request`), and one past `BinaryHttpLimits` an encapsulated `413`
  (text `content too large`); no `ObliviousRequestEvent` follows. `OpenRequest` gives the `ResponseSealer` for both. This replaces
  the earlier plain `400` for malformed Binary HTTP.
- Replay is not detected (RFC 9458 section 6.5 puts it on the server's policy); the limit is listed under Consequences.

### 4. The relay

- Option `--ohttp-relay <path>=<gateway URL>`, repeatable (at most 16 relays), the path as in decision 3 and the URL an `http`
  URL with a host, a port (default 80) and a path. The relay is a separate resource from a gateway in the same instance; one
  instance may be a gateway, a relay, or both, each at its own path (a relay path equal to the gateway path is refused at
  start).
- A `POST` of `Content-Type: message/ohttp-req` at the relay path is forwarded through `IOriginConnector.ConnectAsync` to the
  gateway's host and port, as a new `POST` of HTTP/1.1 with exactly these fields: `Host` (the gateway's), `Content-Type:
  message/ohttp-req`, `Content-Length`, `Connection: close`, and `Accept: message/ohttp-res` (the one field the client's own
  request would also carry). Nothing else passes: not `Cookie`, `Authorization`, `Proxy-Authorization`, `Forwarded`,
  `X-Forwarded-For`, `Via`, `User-Agent`, `Accept-*`, `Referer`, `Origin`, or an unknown field (RFC 9458 section 6.2 "SHOULD NOT
  forward unknown fields"; section 6.2.1: add nothing that identifies the client), and the relay adds no `Via` or `Forwarded`
  of its own. The client's address is never in the forwarded bytes.
- The gateway's answer: a `200` with `Content-Type: message/ohttp-res` is returned byte for byte, status, that media type and
  body, with no other gateway field. Any other answer from the gateway (a plain 4xx or 5xx of decision 3) is returned with the
  gateway's status, its `Content-Type` and its body, nothing else (RFC 9458 section 5.2: it is the gateway's to give).
- A gateway that cannot be reached (`OriginConnectionException`: not found, refused, unreachable, not allowed) is `502 Bad
  Gateway`, a timeout is `504 Gateway Timeout` (RFC 9458 section 5), each with the fixed text `bad gateway` and
  `gateway timeout`, never the address or the failure. A request over 1 MiB is `413`. Another media type is `415`.
- **Loopback confinement.** The relay opens connections only to loopback in `surl-mcp`: `StartServerSafetyCheck` refuses a
  `--ohttp-relay` whose gateway host is not loopback unless `surl-mcp` itself was started with `--allow-non-loopback`, and the
  connector is the same `AllowedOriginRule`-guarded one the proxy uses. At the command line and in `Surl.Api` the connector's
  rule applies as `--proxy-allow-origin` does: without it only loopback is reachable, and a wider rule needs the option the
  proxy already has, which prints its warning. The relay adds no new loosening.
- **`https` gateway URLs** are refused at start in this chain (`--ohttp-relay` message naming the scheme, exit 2) because
  `IOriginConnector` opens plain connections. The task of decision 9 adds them.
- A relay and gateway in the same instance (a loopback test in one process) work because the relay connects to the gateway's
  own listener; a relay does not short-circuit to the local gateway, so the test exercises two exchanges.

### 5. Errors the gateway maps (BL-2678 names the results)

`Surl.ObliviousHttp` returns named results, never exceptions: `UnknownKeyId`, `UnsupportedSuite`, `TruncatedMessage`,
`OpenFailed`, `MalformedBinaryHttp`, `TooLarge`. The HTTP server maps them to decision 3's statuses, one table in one place.

### 6. Stand-in contract (ADR-0210 decision 6)

1. **Store.** None. The gateway key and its configuration are fixed for the instance's life and are not a store: they are
   read from the gateway path, so a test needs no operation, and the private key is never in a store, a snapshot or an event.
2. **Events.** The outer exchange is the HTTP server's normal exchange (a `POST` at the gateway or relay path, request and
   answer bytes as ciphertext). One new event kind, `ObliviousRequestEvent(long? ExchangeId, string Scheme, string Method,
   string Authority, string Path, int Status)`, is published by the gateway after the inner request is answered, with the
   outer exchange's id, so a test sees what the target received without seeing the client. It carries the inner method,
   authority, path and the status of the inner answer, and no field value and no body. Following ADR-0189's
   `CookieReceivedEvent`, BL-2679 adds the record to `Surl.Protocol.Abstractions`, and follows ADR-0171 so it reaches
   `Surl.Api`, `Surl.Mcp` and the control endpoint. The inner request is also answered by the same pipeline, so its own
   effects publish as a request on this instance does (a login as a `LoginJudgedEvent`, a cookie as a `CookieReceivedEvent`).
   The relay publishes only its exchange (its forwarded request is a connection to the gateway, shown by the gateway's own
   exchange when it is `surl`). A key configuration read is an ordinary exchange. No event holds key material, a nonce or a
   ciphertext beyond the exchange bytes ADR-0182 already bounds.
3. **Seed, reset, snapshot.** No store, so nothing to seed through `--seed`; the key is seeded by `--ohttp-key` or
   `--ohttp-seed` (decision 8). Reset and snapshot do not change the key (the gateway is configuration, as a served
   directory is).
4. **Faults.** At the gateway: `delay`, `drop` and `error` with `path=<gateway path>` apply to the outer exchange (a client
   sees a dropped connection or a chosen plain status, which RFC 9458 section 5.3 says a client must treat as unprotected);
   the inner request meets the instance's faults for its own path as any request does, so `error;path=/hello.txt;status=503`
   yields an inner `503` inside a sealed outer `200`. At the relay: `delay`, `drop` and `error` with `path=<relay path>`
   apply before forwarding. `refuse-login` applies to the inner request's login. `out-of-space` does not apply. No new fault
   kind.
5. **Time and randomness.** The key and every response nonce come from an `IOhttpRandom` of the library (`NextBytes`), with a
   cryptographic implementation by default and a seeded one under decision 8. No time reads are needed (RFC 9458 has no expiry
   in the base format); the relay's gateway timeout uses the injected `TimeProvider` through the connector's timeout.

### 7. The three hosts and `--aihelp`

- `surl`: `--ohttp-gateway <path>`, `--ohttp-relay <path>=<gateway URL>` (repeatable), `--ohttp-key <file>` and
  `--ohttp-seed <n>`, each with its `OptionArgumentType` (`--ohttp-key` is a path member, classified in
  `CommandLinePathMembers.cs` and read through `ReadStartFile`, as the other key files), categories `http`, `security` and
  `testing` where the rule fits, and `-K` file lines of the same names. `--ohttp-key` and `--ohttp-seed` without
  `--ohttp-gateway` are refused with exit 2. Without any `--ohttp-*` option the HTTP servers get neither handler and answer
  byte for byte as before. `SURL_EXTENSIONS=0` does not turn these off (kind A, ADR-0210 decision 4).
- `Surl.Api`: `SurlServerOptions` members `OhttpGatewayPath`, `OhttpRelays` (a list of path and gateway URL pairs),
  `OhttpKey` (the private key's hexadecimal digits as a string, so an in-memory test needs no file) and `OhttpSeed`. Added,
  never repurposed; a null or misused value is an `ArgumentException`. A test reads the key configuration from the running
  instance through its HTTP client, or reads the gateway's `KeyConfiguration` bytes with `Surl.ObliviousHttp`'s
  `OhttpKeyConfiguration.Read`.
- `surl-mcp`: `start_server` takes the same through `arguments` (the option names), so no new tool; a `--ohttp-key` path is a
  local path `StartServerSafetyCheck` already classifies, and `get_exchanges` shows the outer exchange and the
  `ObliviousRequestEvent` the way it shows any event.
- `--aihelp`: the `http` topic gains the gateway and relay (BL-2683) and `testing` the seed. No new topic: OHTTP is not a
  scheme. The example runs a gateway and a relay and shows `curl -o keys.bin http://127.0.0.1:8081/gateway`. No new
  `SurlExitCode` member: refusals use `FailedInit` and `CouldNotReadFile`.

### 8. Determinism

- `--ohttp-seed <n>` (`SurlServerOptions.OhttpSeed`, 0 to 2^63-1) makes the gateway key (unless `--ohttp-key` gives it) and
  every response nonce repeatable. It is not `--random-seed`: ADR-0124 decision 6 keeps keys and nonces off
  `IIdentifierRandom`, and widening `--random-seed` would make every non-secret source predictable too. The seeded
  `IOhttpRandom` is HMAC-SHA256 in counter mode over the seed and a label (`key`, `response-nonce`), one stream per label, as
  ADR-0211 decision 8. Because a response nonce is also the HPKE exporter's salt, a seeded gateway's responses are
  repeatable only if the client's encapsulated request is repeatable too (the sealed request's ephemeral key is the client's).
- A seeded key is guessable, so the option is a loosening and writes `warning: --ohttp-seed makes the Oblivious HTTP gateway
  key and every response nonce predictable` on standard error, a constant.
- X25519's public key is derived deterministically from the 32-byte seed output (RFC 9180 clamping in the library), so the
  same seed gives the same key configuration, and a test pins it.

### 9. What this means for the chain

Each change is logged in the task:

- **BL-2676** also builds ChaCha20-Poly1305 and takes RFC 9180 A.2.1's vector, and references `Surl.Cryptography.ChaCha20` and
  `Poly1305` as well as `Curve25519`.
- **BL-2677** has no reference beyond `Surl.Cryptography.Hpke` (added by BL-2678), no `HttpRequest` and no `HttpAnswer`.
- **BL-2678** adds `IOhttpRandom` with its cryptographic and seeded implementations, advertises both AEADs (Appendix A's
  bytes), and names the results of decision 5.
- **BL-2679** adds `ObliviousRequestEvent` with its ADR-0171 reach, serves the key configuration on the gateway path and the
  well-known path, applies decision 3's statuses, and redacts nothing new (an inner `Authorization` is in ciphertext).
- **BL-2680** applies decision 4: the exact forwarded fields, `502` and `504`, `413`, and the in-memory connector tests; plain
  `http` gateway URLs only.
- **BL-2681** adds `--ohttp-key` and `--ohttp-seed` beside the two options and the grammar of decisions 3 and 4.
- **BL-2682** names the four `SurlServerOptions` members of decision 7.
- **BL-2683** puts the prose in the `http` topic and the seed in `testing`.
- **Two tasks are filed**: pin pinned upstream curl's requests against the gateway and the relay (`UpstreamCurl...Tests`,
  depending on BL-2680), and let a relay forward to an `https` gateway URL.

## Consequences

Good:
- HPKE is a reusable primitive for ODoH (item 15) and later; Binary HTTP and OHTTP sit beside the HTTP server with no socket.
- The gateway answers from the same instance, so every route, file, login and fault a test already has applies to the inner
  request, and a test sees both layers on the one event stream.
- Nothing is added to a default run; a relay cannot reach beyond what the connector's rule allows.

Costs and caveats:
- Replay is not detected (RFC 9458 section 6.5): the same sealed request is answered each time. A test that needs replay
  refusal uses a fault rule or a route that counts.
- One key, one id and one KEM per instance; key rotation is a second instance. A client that seals to another KEM, KDF or AEAD
  gets `422`.
- The relay forwards to `http` gateways only until the task of decision 9 lands.
- Inner authority and scheme are not checked.
- A seeded gateway is guessable and says so.

## Alternatives considered

- **Put OHTTP in `Surl.Protocol.Http.UnitLibrary`.** Rejected: Binary HTTP and the encapsulation have their own formats and
  vectors, and ADR-0210 decision 3 sends a piece with its own format to a library beside the server.
- **An extended server on its own scheme.** Rejected: the gateway and relay are `http` paths, an original server's answers.
- **Use `--random-seed` for the key and nonces.** Rejected: ADR-0124 decision 6.
- **A separate target for the gateway (RFC 9458 section 6.10's other shape).** Rejected for this chain: the co-located target
  is what the book's recipe needs, and a proxying gateway would widen what the instance may reach. A later option can add it.
- **Advertise only AES-128-GCM.** Rejected: the configuration would differ from Appendix A, the only vector, and the
  ChaCha20-Poly1305 primitives already exist.
- **Let the Curl port's OHTTP client be an `Integration` client.** Rejected: ADR-0210 decision 2, kind A.

## Amendment 1 (2026-12-12, BL-2679, decided by Claude under Stewart's delegation)

Built as ObliviousRequestEvent(long? ExchangeId, string Scheme, string InnerScheme, string Method, string Authority, string Path, int Status). Scheme is the scheme the outer request arrived on, as every event's Scheme is, so the scheme filter of Surl.Api, Surl.Mcp and the control endpoint still works; the inner request's scheme is InnerScheme (decision 6 item 2 named it Scheme). Path is the inner path without its query, since a query may hold a token. RFC 9540 section 5 was read: /.well-known/ohttp-gateway is a gateway resource, so it answers POST as well as GET. RFC 9458 section 5.1 (an inner Expect: 100-continue must be an error) is an encapsulated 417. Section 5.2 puts a malformed Binary HTTP request after the encapsulation is removed, so its answer should be encapsulated; decision 3 said plain 400, and the gateway does that until BL-2874 changes it.

## Amendment 2 (2026-12-12, BL-2785, decided by Claude under Stewart's delegation)

Decision 4's refusal of `https` gateway URLs is lifted at the library seam. `ObliviousRelayEndpoint` has a second constructor that takes an `IOriginTlsConnector` (ADR-0222 decision 4; BL-2805) and a `verifyCertificate` choice that defaults to `true`; no second seam was added, and the server still constructs no socket or `SslStream`. The connection is opened with the gateway host as both the host to reach and the server name (SNI and the name the certificate must carry), so a certificate that does not chain to a trusted root or does not name the gateway fails the handshake. That failure, like every other connector failure, is `502` with the text `bad gateway` (RFC 9458 section 6.2 leaves the relay-to-gateway hop to HTTP; section 6 requires only that the relay be a distinct party, and RFC 9110 section 15.6.3 gives 502 for an invalid upstream). The forwarded bytes are unchanged except that the `Host` field omits port 443 rather than port 80 for an `https` gateway. `AllowedOriginRule` still decides which addresses may be reached. Accepting any certificate (`verifyCertificate: false`) can only be asked for by the caller, and the command line that builds the endpoint (BL-2681) must make it an explicit option in the security category with a startup warning; nothing passes it today. Parsing `--ohttp-relay /relay=https://host:port/gateway` is BL-2681's.

## Amendment 3 (2026-12-12, BL-2681, decided by Claude under Stewart's delegation)

The options are built as decisions 3, 4, 7 and 8 name them, plus one amendment 2 asked for: `--ohttp-relay-insecure` (a negatable flag in the `http`, `security` and `testing` categories, with an explanation and the start warning `surl: warning: --ohttp-relay-insecure lets the Oblivious HTTP relay trust any gateway certificate`) makes every relay to an `https` gateway accept any certificate; without it the certificate is checked. It is refused unless some `--ohttp-relay` names an `https` gateway. An `https` gateway URL in `--ohttp-relay` is accepted (port 443 by default). A relay path equal to the gateway path or to `/.well-known/ohttp-gateway` on an instance that has a gateway is refused at start (exit 2), as is a relay path given twice. `Http3ProtocolServer` gained `ObliviousRelays` so a relay is also answered over HTTP/3, as the gateway is. `StartServerSafetyCheck`'s loopback rule for `--ohttp-relay` (decision 4) is not built here: the origin connector's allowed-origin rule already confines a relay to loopback unless `--proxy-allow-origin` widens it, and that option already has its own check; BL-2682 decides whether a second check is wanted.

## Amendment 4 (2026-12-12, BL-2682, decided by Claude under Stewart's delegation)

`StartServerSafetyCheck` gets no loopback rule for `--ohttp-relay`; decision 4's "Loopback confinement" paragraph is replaced by this. A relay opens its connection through the same origin connector the proxy uses, under `AllowedOriginRule.LoopbackOnly` unless `--proxy-allow-origin` widens it, and `StartServerSafetyCheck` already refuses a `--proxy-allow-origin` that admits anything but loopback unless `surl-mcp` was started with `--allow-non-loopback`. A second check on the relay's gateway host would refuse nothing the connector does not already refuse (a relay to a non-loopback gateway starts, and each request gets `502 bad gateway`), and would make a relay the one option whose host is judged twice. `SurlServerTests.OhttpRelay_ToAGatewayBeyondLoopback_IsRefusedByTheConnectorAs502` and `StartServerToolTests.StartServer_OhttpGatewayAndRelayInArguments_GetExchangesShowsTheSealedAnswer` pin it. `--ohttp-key` is a path member `StartServerSafetyCheck` already classifies. `SurlServerOptions` also has `OhttpRelayInsecure` (`--ohttp-relay-insecure`, warns), which decision 7 did not name; relays are `SurlObliviousRelay(Path, GatewayUrl)` records. A key is held as hex text in memory and given to the parser as the path `surl-api-ohttp-key.hex`.
