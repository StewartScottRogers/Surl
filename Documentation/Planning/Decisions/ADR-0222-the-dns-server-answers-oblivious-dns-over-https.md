# ADR-0222 — The DNS server answers Oblivious DNS over HTTPS as a target and as a proxy

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2730, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind B, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md)
  (the extended servers and the Curl port as a live `Integration` client), [ADR-0092](ADR-0092-how-the-dns-server-answers-dns-and-its-encrypted-transports.md)
  (the DoH listener and its limits), [ADR-0158](ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md)
  (the zones are the DNS store's), [ADR-0215](ADR-0215-the-oblivious-http-relay-and-gateway.md) (HPKE, the seed opt-in,
  the relay's forwarded fields), [ADR-0088](ADR-0088-how-surl-serves-the-http-connect-proxy-and-the-https-proxy.md)
  (`IOriginConnector`, `--proxy-allow-origin`), [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (decision 6: keys and
  nonces are never seeded from `IIdentifierRandom`), [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md)
  (a new event kind), [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3.
- **Amends:** ADR-0002 decision 3's table (one row; decision 1).
- **Acted on by:** BL-2731 to BL-2737, and the two tasks this ADR files, BL-2805 (the outbound TLS seam) and BL-2806 (an
  upstream curl pin).
- **Oracle:** the specifications, kind B under ADR-0210: RFC 9230 and RFC 9180 (sections 4, 5, 6, 7 and A.1.1 for HPKE),
  RFC 8467 (padding), RFC 9209 (`Proxy-Status`), RFC 8484 (the DoH message the plaintext carries). Section numbers were read
  from the RFC text on 2026-12-11: 4.1 request, 4.3 response (errors), 4.5 metadata, 5 configuration encoding, 6.1 message
  format, 6.2 encryption and decryption routines, 7 client behaviour, 8 target behaviour, 9 compliance (the mandatory suite),
  11.2 proxy policies. **Two corrections to BL-2730's wording:** RFC 9230 defines no `/.well-known/odohconfigs` path
  (sections 3 and 5 leave discovery out of scope) and no target path; and the proxy and target statuses are in 4.1, 4.3 and 8,
  not "4.2, 4.3 and 7". The well-known path is therefore a convention (the one deployed ODoH targets and the Curl port's
  client use), judged by nothing, and marked so in the code and the `--aihelp` text. Pinned upstream curl 8.21.0's `--help all`
  (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11, as recorded in BL-2730 and ADR-0210
  decision 2) has no `--odoh-*`: its `--doh-url` is plain RFC 8484 DoH, which `surl` already answers. Upstream curl cannot seal
  a query, so it is not the client; it can fetch the configs (`curl -k -o configs.bin <url>/.well-known/odohconfigs`) and post a
  sealed query a test made (`curl -k -H 'Content-Type: application/oblivious-dns-message' --data-binary @query.bin <url>/dns-query`).
  Those are measured with `Record-CurlExchange.ps1` before any byte is pinned (BL-2806). The Curl port's ODoH client (its
  ADR-1127) is named in prose only as the thing the book's recipe uses, never an expected value; as ADR-0083's exception
  allows, it may connect as a live client in `Integration` tests only (BL-2737).

## Context

The book's `oblivious-doh-hide-lookups-from-the-resolver` recipe (and its C# and agent twins) wants a resolver that the
client reaches only through a proxy, so the proxy sees who asked but not what, and the target sees what but not who. In the
repro `surl` serves no `/.well-known/odohconfigs`, so the Curl port's client exits 6. Read from source on 2026-12-11:

- DoH lives on a `dns://` listen URL whose transports include `https` (`--dns-transport https`, TLS by `--cert` or
  `--self-signed`; ADR-0092 decision 5). `DnsConnectionRoutingProtocolServer` picks `DnsOverHttpsHandler` (`/dns-query`,
  HTTP/1.1 and HTTP/2, `IHttpRequestHandler` and `IHttp2StreamHandler`) for such a listener, over the `DnsZoneSet`. There is no
  DoH over HTTP/3 (ADR-0086 decision 6), so ODoH has none either.
- `Surl.Extended.Protocol.DnsQuery` references `Surl.Content`, `Surl.Protocol.Abstractions`, `Surl.Http2`, `Surl.HttpServing`
  and `Surl.Quic`, and no cryptography library.
- `Surl.Cryptography.Hpke` (BL-2676, ADR-0215) has `HpkeBaseMode.SetupBaseR`, `SetupBaseS`, and `HpkeContext.Seal`,
  `TryOpen` and `Export`, for DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, AES-128-GCM and ChaCha20-Poly1305. It has no public-key
  derivation member (`Curve25519` does).
- RFC 9230 requires the proxy URI template and the target URI to be `https` (4.1). `IOriginConnector` opens plain connections
  only; ADR-0215 left an `https` relay hop to BL-2785 for the same reason. The ODoH target `surl` serves is on a TLS-only
  DoH listener, so the proxy cannot reach it without a TLS client hop.

## Decision

### 1. Kind, placement and what is shared with Oblivious HTTP

- **Kind B** (ADR-0210): a feature of `Surl.Extended.Protocol.DnsQuery`, on the `dns` scheme's DoH listener. It is switched
  off by `SURL_EXTENSIONS=0`: the server is not composed and each `--odoh-*` option is refused with
  `SurlExitCode.UnsupportedProtocol` naming nothing about the switch (ADR-0210 decision 4).
- **Code.** `Surl.Extended.Protocol.DnsQuery.UnitLibrary` gains: `ObliviousDohConfigs` (writer), `ObliviousDohMessage` (reader
  and writer), `ObliviousDohTarget` (opens a query, seals a response; named results, never exceptions: `UnknownKeyId`,
  `WrongMessageType`, `OpenFailed`, `BadPadding`, `MalformedDnsMessage`), `ObliviousDohProxy`, and an `IObliviousDohRandom`
  (`NextBytes`) with a cryptographic and a seeded implementation (decision 7). `DnsOverHttpsHandler` routes to them. No new
  library: the encodings are about 200 lines, belong to this server, and nothing else uses them.
- **Shared with ADR-0215: the primitive only.** Both use `Surl.Cryptography.Hpke`'s X25519 suite. Nothing else is shared:
  ODoH's message, key id and response-key derivation differ from RFC 9458, `Surl.ObliviousHttp` is HTTP-specific
  (Binary HTTP), and a protocol server must not reference another server's library. The seeded random is a second small
  implementation, not a shared one, for the same reason. One additive member, `HpkeBaseMode.ComputePublicKey(privateKey)`,
  is added to the HPKE library (BL-2731) so DnsQuery does not reference `Surl.Cryptography.Curve25519`.
- **ADR-0002 decision 3's table gains one row:** `Surl.Extended.Protocol.DnsQuery.UnitLibrary` may reference
  `Surl.Cryptography.Hpke.UnitLibrary` (and, for the existing references, nothing changes). BL-2731 adds the project reference
  and the `ProtocolIsolationTests` row. No other protocol server references `Surl.Cryptography.Hpke` from this ADR; Http's
  row comes from ADR-0215.

### 2. The suite, the configuration and the key id

- One suite: DHKEM(X25519, HKDF-SHA256) `0x0020`, HKDF-SHA256 `0x0001`, AES-128-GCM `0x0001`: exactly what RFC 9230 section 9
  requires and no more. One `ObliviousDoHConfig` per instance, version `0x0001`, so `ObliviousDoHConfigs` is the two-byte list
  length, then `0001 <len> 0020 0001 0001 0020 <32-byte public key>`; a test checks it byte by byte against a hand-written
  vector (BL-2731). A client that seals to another suite cannot, since the configuration lists none.
- `key_id = Expand(Extract("", config), "odoh key id", 32)` over the serialized `ObliviousDoHConfig` (6.1; amended by Amendment 1: `config` is the `ObliviousDoHConfigContents`), with
  HKDF-SHA256 from the BCL.
- Served on `GET` (and `HEAD`, without a body) at `/.well-known/odohconfigs` as `200` with `Content-Type: application/octet-stream`
  and no cache field: the configuration changes only with a restart or a new key, and a test is never served a stale one. Any
  other method on the path is `405` with `Allow: GET, HEAD`.
  It is the same answer over HTTP/1.1 and HTTP/2, behind the same login as `/dns-query`.
- **Key source**, in order: `--odoh-key <file>` (one X25519 private key as 64 hexadecimal digits, optional surrounding
  whitespace; any other content is a `CouldNotReadFile`-class refusal at start naming the file and never its content), otherwise
  with `--odoh-seed` a key derived from the seed (decision 7), otherwise a key from `RandomNumberGenerator`. The private key is
  never in a store, a snapshot, an event or a log.

### 3. The target

- Opt-in `--odoh-target`. Without it `/.well-known/odohconfigs` is `404` and `/dns-query` answers byte for byte as before.
- A `POST` to `/dns-query` with `Content-Type: application/oblivious-dns-message` is an ODoH query (the same path as DoH,
  told apart by the media type, as the Curl port's client and deployed targets do). Other content types keep today's answers.
  RFC 9230 4.1: the media type and the method are validated.
- **Judging order** (section 8): length over 65 535 octets plus header `413`; a `message_type` other than `0x01`, a body that does
  not parse, a failed decryption, non-zero padding, or a `dns_message` that is not a DNS message, each `400`; a `key_id` that
  is not the instance's, `401`. The key id is checked before decryption, so a stale key is `401` and a corrupt body `400`. No
  body text echoes key material, the message or the cause (NFR-019); the answer is a fixed text.
- **Answering.** The opened message goes to the same `DnsQueryAnswerer` over the same `DnsZoneSet` as every other transport, so
  the zones, their seeding through `dns_zones` and `add_dns_zone` (ADR-0158), the response codes (`NXDOMAIN`, `REFUSED`,
  `SERVFAIL` are `200`: RFC 9230 4.3) and the DNS faults already defined apply unchanged.
- **Response** (RFC 9230 6.2): `resp_nonce` is 16 random octets (`max(Nn=12, Nk=16)`); the secret is
  `context.Export("odoh response", 16)`; salt is `Q_plain || len(resp_nonce) || resp_nonce` with a two-byte length (confirmed by Amendment 1, where `Q_plain` is the whole
  decrypted `ObliviousDoHMessagePlaintext`); the key is
  `Expand(prk, "odoh key", 16)` and the nonce `Expand(prk, "odoh nonce", 12)`; the AAD is `0x02 || len(resp_nonce) || resp_nonce`.
  The plaintext's padding is zeros to the next multiple of 468 octets (RFC 8467's response block length), so a test can show
  that two answers of different size are the same length. `200`, `Content-Type: application/oblivious-dns-message`, `Cache-Control:
  no-store` (4.1: not cached). The query's padding (any length of zeros up to the 65 535 limit) is accepted.
- HTTP/1.1 and HTTP/2 both; a test over each (BL-2732).

### 4. The proxy

- Opt-in `--odoh-proxy`; path `/odoh-proxy` (RFC 9230 defines no proxy path; the client's template is
  `https://<host>/odoh-proxy{?targethost,targetpath}`, which the Curl port's client and deployed proxies fill the same way).
  Without the option the path is `404`.
- **Request judging** (4.1): method other than `POST` `405` with `Allow: POST`; another `Content-Type` `415`; `targethost` or
  `targetpath` missing, repeated, empty, containing a control character, `targetpath` after percent-decoding not starting with
  `/`, a body over 65 535 plus header or empty: `400` (`413` for too large), each with `Proxy-Status: surl; error=http_request_error`.
  `targethost` is a host, or `host:port`; the port defaults to 443.
- **Which targets** (secure by default; RFC 9230 11.2 names this the proxy's policy): the same `AllowedOriginRule` as the HTTP
  proxy, so **loopback only** unless `--proxy-allow-origin` widens it, which already writes its warning. The narrower reading,
  "the instance's own listener only", is rejected: the stand-in's usual shape is a proxy instance and a target instance side by side
  on two ports in one test. A target the rule refuses is `403` with `Proxy-Status: surl; error=http_request_denied`
  (RFC 9230 4.1's optional non-standard-port refusal covers the same case). The proxy adds no loosening of its own except decision 4's
  certificate option.
- **Seam.** The hop is `https` (RFC 9230 4.1). It cannot use `IOriginConnector`, which opens plain connections. This ADR adds the
  smallest seam, filed as **BL-2805**: `IOriginTlsConnector` in `Surl.Protocol.Abstractions` (`ConnectAsync(host, port, serverName,
  verifyCertificate, timeout, cancellationToken)` returning the TLS-wrapped `IConnection`, ALPN `http/1.1`), implemented only
  by `Surl.Networking` over `SslStream` under the same `AllowedOriginRule` as `IOriginConnector`, faked by an
  `InMemoryOriginTlsConnector`. The proxy never constructs an `SslStream`. BL-2785 (the OHTTP relay's `https` gateway) uses the
  same seam; its Log says so. A target is always `https`; a plain `http` target is not offered (nothing in the RFC allows it).
- **Certificate verification** is on: the target's certificate must validate for `targethost` against the platform store. A test
  whose target is a `surl --self-signed` listener sets `--odoh-proxy-insecure` (a loosening, `-k`'s counterpart: the hop accepts
  any certificate), which writes `warning: --odoh-proxy-insecure lets the Oblivious DoH proxy trust any target certificate` on
  standard error, a constant.
- **Forwarded request** (4.5, as ADR-0215 decision 4): `POST <targetpath> HTTP/1.1` with exactly `Host` (the target's), `Content-Type:
  application/oblivious-dns-message`, `Accept: application/oblivious-dns-message`, `Content-Length` and `Connection: close`, and the
  body unchanged. Nothing else passes: not `Cookie`, `Authorization`, `Proxy-Authorization`, `Forwarded`, `X-Forwarded-For`, `Via`,
  `User-Agent`, `Origin`, `Referer` or an unknown field, and the proxy adds none of its own. The client's address is never in the
  forwarded bytes. The proxy's own login (ADR-0092) judges the client's request and is not forwarded (11.3).
- **Answer.** The target's status and body are returned unchanged (4.3), with `Content-Type` from the target and an added
  `Proxy-Status: surl; received-status=<status>`. A target that cannot be connected to or answers nothing readable is `502` with
  `Proxy-Status: surl; error=connection_refused` (or `destination_not_found`, `connection_timeout`, `tls_protocol_error`,
  `http_response_incomplete`, by cause, RFC 9209's types), body the fixed text `bad gateway`, never the address or the failure. A
  timeout is `504` with `connection_timeout`; the timeout uses the injected `TimeProvider` through the connector.
- The proxy is blind to the query: it never reads inside the body, so its event cannot name the domain (decision 5).
- HTTP/1.1 and HTTP/2 inbound, a test over each (BL-2733); one hop outbound per request, no connection reuse.

### 5. Stand-in contract (ADR-0210 decision 6)

1. **Store.** None new. The answers come from the **DNS zones**, which are the existing DNS store's (`dns_zones`, `add_dns_zone`,
   reset, snapshot and restore of ADR-0158), so seeding a zone seeds ODoH, and cross-protocol scenarios (resolve a name through
   ODoH, fetch the address over HTTP) need no glue. The key and its configuration are fixed for the instance's life, not a store:
   read from the well-known path, never snapshotted; reset and restore do not change them.
2. **Events.** The outer request is the DoH listener's ordinary exchange (ciphertext bytes, bounded by ADR-0182). One new event
   kind `ObliviousDnsEvent(long? ExchangeId, string Role, string? Name, string? RecordType, string? ResponseCode, string? TargetHost,
   string? TargetPath, int Status)`: `Role` is `target` or `proxy`. The **target** publishes it after sealing: `Name` the question asked,
   `RecordType` and `ResponseCode` the answered, `Status` the outer status (including `400` and `401`, with no name when the query
   did not open). The **proxy** publishes it after relaying: `TargetHost`, `TargetPath` and the relayed `Status`, and never a name
   (it cannot know). So a test sees what was asked and answered at the target, and who asked what at neither. No event holds key
   material, a nonce, a plaintext beyond the question's name and type, or a ciphertext beyond the exchange bytes. The record is
   added to `Surl.Protocol.Abstractions` by BL-2732 and reaches `Surl.Api`, `Surl.Mcp` and the control endpoint by
   ADR-0171's route (BL-2735 names the host members). The Curl port's `Integration` test asserts on it (BL-2737).
3. **Seed, reset, snapshot.** `--odoh-key` and `--odoh-seed` seed the key (decision 7); zones are seeded as the DNS store is.
4. **Faults.** `delay`, `drop` and `error` with `path=/odoh-proxy`, `path=/dns-query` or `path=/.well-known/odohconfigs` apply to the
   outer exchange, as to any DoH request (a client sees a dropped connection or a chosen status; a client reading an `error`
   status reads it as an unprotected answer). `refuse-login` applies to every outer request when accounts are set. The DNS
   faults already applied to the answerer apply to the opened query. `out-of-space` does not apply. No new fault kind.
5. **Time and randomness.** Time comes from the injected `TimeProvider` (the proxy's connect timeout; no expiry in the format).
   Key and response nonces come from `IObliviousDohRandom`, never from `IIdentifierRandom` (ADR-0124 decision 6).

### 6. The three hosts and `--aihelp`

- **`surl`** (BL-2734): `--odoh-target`, `--odoh-proxy`, `--odoh-key <file>` (a path member, classified in
  `CommandLinePathMembers.cs`, read through `ReadStartFile`), `--odoh-seed <n>`, `--odoh-proxy-insecure`, each with its
  `OptionArgumentType`, categories `dns`, `security` and `testing` where the rule fits, and `-K` lines of the same names. The
  example is `surl --dns-transport https --self-signed --odoh-target --odoh-proxy --odoh-proxy-insecure --directory zones
  dns://127.0.0.1:0` (BL-2734's goal wrote an `http://` URL; ODoH rides the DoH listener, so the goal is corrected). Refusals,
  exit 2 (`FailedInit`) naming the option and never the key: any `--odoh-*` without a `dns` listen URL that serves `https`;
  `--odoh-key` or `--odoh-seed` without `--odoh-target`; `--odoh-proxy-insecure` without `--odoh-proxy`; a duplicated option;
  an unreadable key file is `CouldNotReadFile`. No new `SurlExitCode` member.
- **`Surl.Api`** (BL-2735): `SurlServerOptions` members `OdohTarget`, `OdohProxy`, `OdohKey` (the private key's hex digits as a
  string, so an in-memory test needs no file), `OdohSeed` (`long?`) and `OdohProxyInsecure`. Added, never repurposed; a test
  of an extended server sets `AreExtensionsTurnedOn = true`. A test reads the configuration through the instance's HTTP client or
  `ObliviousDohConfigs.Read`.
- **`surl-mcp`**: `start_server` takes the same through `arguments` (the option names); no new tool; a key path is a local path
  `StartServerSafetyCheck` already classifies; the proxy's reach is loopback unless `surl-mcp` itself was started with
  `--allow-non-loopback`, and `get_exchanges` shows the exchanges and the events.
- **`--aihelp`**: the `dns` topic gains the prose and an example (BL-2736): the options, the three paths, that the well-known path is
  a convention, the proxy's loopback limit and the key source. The example's curl line is upstream curl fetching the configs with
  `-k`, never an `--odoh-*`. No new topic and no new scheme.

### 7. Determinism

- `--odoh-seed <n>` (0 to 2^63-1) makes the key (unless `--odoh-key` gives it) and every `resp_nonce` repeatable. It is not
  `--random-seed` (ADR-0124 decision 6). The seeded `IObliviousDohRandom` is HMAC-SHA256 in counter mode over the seed and a label
  (`key`, `response-nonce`), one stream per label, as ADR-0211 decision 8 and ADR-0215 decision 8. A seeded key is guessable, so
  the option is a loosening and writes `warning: --odoh-seed makes the Oblivious DoH key and every response nonce predictable`
  on standard error, a constant.
- The same seed gives the same configuration bytes, a test pins them. Response bytes repeat only when the client's encapsulated
  query repeats (the sealed query's ephemeral key is the client's).

### 8. What this means for the chain

Each change is logged in the task:

- **BL-2731** also adds `HpkeBaseMode.ComputePublicKey`, `IObliviousDohRandom` with its two implementations, the response padding
  rule and the named results; its criteria gain the key id, the padding and `ComputePublicKey` checks.
- **BL-2732** adds `ObliviousDnsEvent` with its ADR-0171 reach, serves the configs, applies decision 3's statuses and the
  `Cache-Control` rules.
- **BL-2733** depends on BL-2805 (the TLS seam), is on `/odoh-proxy`, uses decision 4's statuses and forwarded fields, and the
  in-memory target is over `InMemoryOriginTlsConnector`.
- **BL-2734** uses decision 6's options (its goal's `http://` URL is corrected to the DoH listener) and adds `--odoh-key`,
  `--odoh-seed` and `--odoh-proxy-insecure`.
- **BL-2735** names the five `SurlServerOptions` members; **BL-2736** the prose; **BL-2737** asserts on `ObliviousDnsEvent` and
  starts a DoH listener with `--self-signed`.
- **Filed:** BL-2805 (the seam) and BL-2806 (the upstream curl pin). BL-2785 is told it can use the seam.

## Consequences

Good:
- ODoH is a few hundred lines on the server that already has the zones, the listener, the login, the faults and the events;
  nothing is added to a default run.
- HPKE is reused as ADR-0215 intended; the TLS seam also unblocks BL-2785.
- A test sees the proxy and target as separate instances with separate observations: the proxy's event holds no name, the
  target's holds no client.

Costs and caveats:
- Replay is not detected (RFC 9230 sets no rule); the same sealed query is answered each time. A test that needs refusal uses a fault.
- One key, one id and one suite per instance; rotation is a second instance. No DoH, so no ODoH, over HTTP/3.
- The proxy reaches `https` targets only, and needs `--odoh-proxy-insecure` for a self-signed `surl` target.
- The well-known path is a convention the RFC does not define.

## Alternatives considered

- **A new library `Surl.ObliviousDoh`.** Rejected: nothing else uses it and the ADR-0215 split was for Binary HTTP's own format.
- **Share `Surl.ObliviousHttp`'s key and random.** Rejected: protocol servers never reference each other's libraries and RFC 9458's
  derivations differ.
- **Proxy over plain `IOriginConnector` to `http` targets.** Rejected: RFC 9230 4.1 requires `https`, and a `surl` target is
  TLS-only, so the stand-in's own target would be unreachable.
- **ODoH on the plain HTTP listener.** Rejected: the HTTP server is an original server and ODoH is the extended `dns` server's
  (ADR-0210 decision 3); the DoH listener already has the zones.
- **Proxy limited to the instance's own listener.** Rejected for the two-instance test shape; the loopback rule is the narrowest
  that works.
- **Several suites.** Rejected: the RFC's mandatory suite is enough for every client of the pinned port.
- **The Curl port's client as proof.** Rejected: ADR-0083 and ADR-0210 decision 2 allow it as a live `Integration` client only.

## Amendment 1 (BL-2854, 2026-12-11): the three points settled against RFC 9230's verbatim text

Decided by Claude under Stewart's delegation. Read from https://www.rfc-editor.org/rfc/rfc9230.txt (the only erratum, 7142, is
rejected and editorial, about the Acknowledgements). ODoH is an extended server (ADR-0083): the RFC is the oracle.

1. **`key_id` input: the `ObliviousDoHConfigContents`, not the whole config.** Section 6.1: "This is computed as
   Expand(Extract("", config), "odoh key id", Nh), where config is the ObliviousDoHConfigContents structure and Extract,
   Expand, and Nh are as specified by the HPKE cipher suite KDF corresponding to config.kdf_id." Decision 2's wording
   ("the serialized `ObliviousDoHConfig`") is superseded. The code already did this.
2. **Response salt: a two-byte length.** Section 6.2: "salt = Q_plain || len(resp_nonce) || resp_nonce". The RFC defines the
   width of `len` only in section 7 ("len(key_id) outputs the length of key_id as a two-byte unsigned integer"); the same notation
   `len(x)` in the AAD lines (`0x01 || len(key_id) || key_id`, `0x02 || len(resp_nonce) || resp_nonce`) is read the same way,
   so `len(resp_nonce)` is two bytes (`0x0010`). Decision 3 stands. The code already did this.
3. **`Q_plain`: the whole decrypted `ObliviousDoHMessagePlaintext`, padding included.** Section 6.2: `Q_plain, error =
   context.Open(aad, ct)` in `decrypt_query_body`, and section 7 step 1: "Creates an ObliviousDoHQuery structure, carrying the
   message M and padding, to produce Q_plain." Section 6.1 defines that structure as `dns_message<1..2^16-1>` then
   `padding<0..2^16-1>`, each with a two-byte length. So `Q_plain` is the opened bytes, length prefixes and padding included, and
   `derive_secrets` takes the opened plaintext, not `dns_message` alone. The code already did this
   (`ObliviousDohOpenedQuery.Plaintext`).

The RFC has no test vectors, so the tests pin hand-worked values: the `key_id` of the RFC 7748 section 6.1 key as a constant
computed separately from the code, and a sealed response frozen for fixed keys, query and seed. No production file changed.
