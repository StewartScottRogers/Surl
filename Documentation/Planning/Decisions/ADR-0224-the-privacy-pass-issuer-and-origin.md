# ADR-0224 — The Privacy Pass issuer and origin the HTTP server hosts

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2745, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3,
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (decision 6: secrets and nonces are never seeded from
  `IIdentifierRandom`), [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md)
  (a new event kind), [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store keyed by name),
  [ADR-0211](ADR-0211-the-oauth-2-0-and-openid-connect-provider.md) and
  [ADR-0215](ADR-0215-the-oblivious-http-relay-and-gateway.md) (the decorator model, the seed opt-in and the event this ADR
  follows).
- **Amends:** ADR-0002 decision 3's table (three rows; see decision 1).
- **Acted on by:** BL-2746 (blind RSA), BL-2747 (encodings), BL-2748 (issuer), BL-2749 (origin), BL-2750 (options), BL-2751
  (`Surl.Api` and `surl-mcp`), BL-2752 (`--aihelp`), BL-2753 (upstream curl pin), and the three tasks this ADR files (BL-2810 the
  `privacy-pass` store and event, BL-2811 the VOPRF library, BL-2812 token type 1).
- **Oracle:** the specifications, kind A under ADR-0210: RFC 9576 (architecture: roles, issuer and origin separation), RFC 9577
  (sections 2.1 and 2.2: the `TokenChallenge`, the `PrivateToken` challenge with `token-key`, the `Authorization: PrivateToken
  token=` redemption, the `Token` layout), RFC 9578 (section 4: the issuer directory; section 5: the issuance request and
  response media types; section 6: token type 2, `TokenRequest`, `TokenResponse`, the token key encoding and key ID; section 5
  of RFC 9577's registry: type 1 is `0x0001`, type 2 is `0x0002`), RFC 9474 (sections 4 and 5, Appendix A) and, for the later
  type 1, RFC 9497 and RFC 9380. Section numbers are from memory of the RFC text and are checked by the build tasks, which
  correct this ADR's Log if one differs (BL-2747 reads RFC 9577 and 9578, BL-2746 reads RFC 9474). Pinned upstream curl 8.21.0's
  `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no Privacy Pass
  option and cannot build a `TokenRequest`. It can still get the challenge (`curl -i <url>`), post a `TokenRequest` the test
  built (`curl -H 'Content-Type: application/private-token-request' --data-binary @request.bin <issuer URL>`), and redeem
  (`curl -H 'Authorization: PrivateToken token=<token>' <url>`); BL-2753 measures those with `Record-CurlExchange.ps1` before
  any byte is pinned. This ADR pins no byte `surl` sends beyond what the RFCs fix. The Curl port's Privacy Pass client is named
  in prose only and is never a client (ADR-0210 decision 2, kind A).

## Context

The book's `privacy-pass-answer-a-private-token-challenge` recipe, with its C# and agent twins, wants a server that answers a
chosen path `401` with a `PrivateToken` challenge and serves it once a valid token comes back, and an issuer that makes such
tokens, so a test exercises a client's whole Privacy Pass flow against one instance. Read from source on 2026-12-11:

- The HTTP server decorates `IHttpRequestHandler` once for HTTP/1.x and HTTP/2 and once in `Http3ApplicationProtocol`
  (ADR-0189, ADR-0209, ADR-0211, ADR-0215), so a handler added there reaches all three versions. The order is faults, login,
  routes (ADR-0201), `--add-header` (ADR-0209), then the content store.
- RFC 9578 defines two token types: type 1 (`0x0001`), privately verifiable, a VOPRF over P-384 with SHA-384 (RFC 9497), and
  type 2 (`0x0002`), publicly verifiable, RSABSSA-SHA384-PSS-Deterministic (RFC 9474) with a 2048-bit RSA key. Type 2 is checked
  by anyone holding the public key, so an origin needs only that; type 1 is checked only with the issuer's secret key.
- The BCL's `RSA` signs and verifies PSS in one step but has no raw operation, so it cannot sign a blinded message. It does
  export the key parameters (`RSAParameters`), and `System.Numerics.BigInteger.ModPow` gives raw RSA, as ADR-0211's `Surl.Jose`
  and BL-2746 do. `RSA.Create(2048)` generates keys but cannot be seeded. SHA-256 and SHA-384 are in the BCL.
- The BCL's `ECDsa` and `ECDiffieHellman` on P-384 give no point addition or scalar multiplication, which a VOPRF needs, so
  type 1 needs a hand-built curve (the standing rule: nothing is left out because the BCL has no primitive).
- The HPKE and Oblivious designs (ADR-0215, ADR-0222) share no primitive with either type: they use X25519, HKDF and AEADs, not
  RSA or P-384. Nothing is reused from them beyond the decorator model, the seed opt-in and the event shape.

## Decision

### 1. Token types and placement (kind A, two horizontal libraries now, one later)

- **Type 2 first, type 1 next.** Type 2 is built by this chain (BL-2746 to BL-2753). Type 1 is decided here and built by two
  filed tasks (decision 9), because it needs a hand-built P-384 and RFC 9380 hash-to-curve and shares nothing with type 2
  beyond the encodings. Nothing is refused because it is hard. `--privacy-pass-type <1|2>` (repeatable) is the reserved name
  for choosing the types an issuer serves: absent means type 2, so type 1 later changes no default.
- `Cryptography/Surl.Cryptography.BlindRsa.UnitLibrary` and `.UnitTests` (BL-2746): RFC 9474 RSABSSA-SHA384-PSS-Deterministic
  (salt length 48, no message randomization) as `Prepare`, `Blind`, `BlindSign`, `Finalize` and `Verify`, EMSA-PSS and MGF1
  hand-written over the BCL's `SHA384`, raw RSA over `BigInteger.ModPow` with the CRT form and the check RFC 9474 section 4.3
  requires. It also holds the **seeded RSA key generation** (a prime search with Miller-Rabin over a seeded stream, 2048-bit
  modulus, public exponent 65537), because `RSA.Create` cannot be seeded (decision 8). It references nothing. The tests are
  RFC 9474 Appendix A's vector. Other RFC 9474 variants cost a parameter and are included if they do no more than that.
- `Protocols/Http/Surl.PrivacyPass.UnitLibrary` and `.UnitTests` (BL-2747): `TokenChallenge`, the `WWW-Authenticate` and
  `Authorization` field values (base64url without padding), type 2 `TokenRequest`, `TokenResponse` and `Token`, the DER
  SubjectPublicKeyInfo token key (RSASSA-PSS, SHA-384, MGF1 SHA-384, salt 48) with its key ID (SHA-256 of that encoding), the
  issuer directory JSON (`System.Text.Json`'s writer, AOT-safe), the checks of decision 4, and a **client side** for tests
  (`PrivacyPassTokenRequester`: challenge to `TokenRequest`, `TokenResponse` to `Token`), which the `privacy-pass` store's
  `mint_token` and the in-process hosts' tests use. It has no socket, no `HttpRequest` and no `HttpAnswer`; it references
  `Surl.Cryptography.BlindRsa.UnitLibrary` only. It is not an extended server and has no scheme.
- ADR-0002's table gains both rows (and the later `Surl.Cryptography.Voprf` row), and `Surl.Protocol.Http.UnitLibrary` may
  reference `Surl.PrivacyPass` and `Surl.Cryptography.BlindRsa` (its isolation row, BL-2748). No other protocol server
  references them. The handlers (issuer, origin) live in `Surl.Protocol.Http.UnitLibrary`, as the tasks say, where they meet
  `HttpRequest` and `HttpAnswer`.

### 2. Issuer and origin in one instance, or apart

- `--privacy-pass-issuer` (flag) makes the HTTP server an issuer. `--require-private-token <path>` (repeatable, at most 64)
  makes it an origin for each path. One instance may be both, either, or neither (neither is today's behaviour). The origin of
  an instance that is also an issuer accepts exactly that issuer's key. RFC 9576's separation of roles is kept in the code (the
  issuer handler and the origin handler share only the key), so a test can also run them in two instances.
- A path is an absolute path with no query and no `..`; one ending in `/` covers everything beneath it, any other is exact.
  Paths of the origin, and the issuer's two paths of decision 3, may not overlap: refused at start.
- **The origin's key** is the issuer's key in the same instance, or `--privacy-pass-token-key <file>` (a PEM or base64url
  SubjectPublicKeyInfo of a 2048-bit RSA key, read as the token key an issuer's directory lists), so an origin can trust an
  issuer elsewhere (another `surl`, a test's own signer). An origin with neither is refused at start (exit 2). The origin never
  holds a private key it does not need.

### 3. The issuer

- **Directory:** `GET /.well-known/private-token-issuer-directory` (RFC 9578 section 4), `200`, `Content-Type:
  application/private-token-issuer-directory`, `Cache-Control: max-age=86400`, body `{"issuer-request-uri":"<request path>",
  "token-keys":[{"token-type":2,"token-key":"<base64url SPKI>"}]}` and no `not-before` (optional in the RFC; BL-2748 reads the
  field list again and corrects this ADR's Log). `HEAD` answers as `GET` without a body; any other method is `405` with `Allow:
  GET, HEAD`. The directory is anonymous (no `-u` login).
- **Request path:** `--privacy-pass-issuer-path <path>` (default `/privacy-pass/token-request`), advertised as
  `issuer-request-uri`. A `POST` with `Content-Type: application/private-token-request` and a body of exactly 259 bytes (the
  type 2 `TokenRequest`: `token_type` `0x0002`, `truncated_token_key_id` one byte, `blinded_msg` 256 bytes) is answered `200`,
  `Content-Type: application/private-token-response`, body the 256-byte `blind_sig` (RFC 9578 sections 5 and 6), `Cache-Control:
  no-store`. Answers outside that: a media type other than the request's `415`; a body that is not 259 bytes, a `token_type`
  other than `0x0002`, or a `truncated_token_key_id` that is not the last byte of the key's ID `400`; a blinded message that is
  not smaller than the modulus `400`; any method but `POST` `405` with `Allow: POST`; a body over 1 KiB `413`. Each carries a
  fixed text body with no echo of the request (NFR-019: no exception text, no bytes).
- **Login:** the request path is judged by the instance's `-u` login when one is configured (the issuer's attestation stand-in:
  RFC 9578 lets an issuer demand client authentication, and `Authorization` is where it goes). A refused login is the instance's
  `401` as for any path, and the fault `refuse-login` applies to it. The directory and the origin's chosen paths are exempt, since
  a token replaces the login there.
- **Key:** a 2048-bit RSA key per instance, from, in order: `--privacy-pass-key <file>` (a PEM `PRIVATE KEY` PKCS#8 or `RSA
  PRIVATE KEY` PKCS#1, read at start through `ReadStartFile`, a path member classified in `CommandLinePathMembers.cs` with
  `ArgumentHoldsSecret`; any modulus other than 2048 bits, a non-RSA key or unreadable text is a `CouldNotReadFile`-class refusal
  naming the file and never its content); else `--privacy-pass-seed <n>` (decision 8); else `RSA.Create(2048)` (default). When
  the key is not from a file, the status line names its key ID (`privacy pass issuer key id <64 hexadecimal digits>`), so a test
  can match it to a `token-key` (the key ID is public). The private key is never in an event, a store, a snapshot, a log or an
  error text. One key and one key ID per instance; rotation is a second instance (the directory is an array so it can list more
  later; adding keys is growth only).

### 4. The origin

- **The challenge** (RFC 9577 section 2.1), built per request for a chosen path: `token_type` `0x0002`; `issuer_name` the
  issuer's authority in lower case, from `--privacy-pass-issuer-name <name>` or, by default, the authority of the request's
  `Host` header (the issuer is this instance); `redemption_context` 32 bytes, the SHA-256 of the UTF-8 path, so each chosen path
  has its own challenge, a token for `/a` is a different challenge from `/b`, and nothing is random; `origin_info` the host of
  the request's `Host` header in lower case without its port. Because the challenge is a function of the request and the
  instance, the origin keeps no per-challenge state: it recomputes the challenge and its SHA-256 digest to check a token.
- **The `401`:** status `401`, `WWW-Authenticate: PrivateToken challenge=<base64url TokenChallenge>, token-key=<base64url
  SubjectPublicKeyInfo>` (the two auth-params in that order, `, ` between, values unquoted and unpadded as RFC 9577's examples
  show; no `max-age`), `Cache-Control: no-store`, `Content-Type: text/plain; charset=utf-8`, body `private token required` (fixed
  text, never a reason). It is the same for no `Authorization`, another scheme, a malformed token and every refusal below; the
  reason is in the event only, so the answer teaches a client nothing it could not already know. HTTP/2 and HTTP/3 answer the
  same fields. The challenge `WWW-Authenticate` is also the answer to a `HEAD` of the path.
- **Accepting a token:** the `Authorization` field is `PrivateToken token=<base64url Token>` (scheme case-insensitive, the one
  credential; any other scheme is "none"). The `Token` is 354 bytes: `token_type` (2), `nonce` (32), `challenge_digest` (32),
  `token_key_id` (32), `authenticator` (256). Judged in this order, the first failure being the reason:
  `malformed` (not base64url, or not 354 bytes), `wrong-type` (not `0x0002`), `unknown-key` (`token_key_id` is not the SHA-256 of
  a key it trusts), `wrong-challenge` (`challenge_digest` is not the SHA-256 of this path's challenge), `bad-signature`
  (RSABSSA-SHA384-PSS-Deterministic verify of `token_type || nonce || challenge_digest || token_key_id` fails), then
  `already-spent`. The request is served by the rest of the chain (routes, `--add-header`, the content store) only when none
  fails.
- **Double spend:** a token is spent once. A per-instance set of spent `nonce`s (32 bytes each) is checked last and written only
  when every other check passes, so a refused token does not burn its nonce. The set is cleared by reset and kept by snapshot
  and restore (decision 6), is capped at 100,000 nonces, and a valid token met at the cap is answered `503` with the fixed text
  `private token memory full` and not served, because forgetting one would let it be spent twice (reset clears it). Tokens are
  not bound to a client address, so a token minted anywhere is good once.
- **Where in the chain:** after the faults, before the routes (ADR-0201), so a route or `--add-header` rule cannot answer a
  chosen path without a token. The chosen paths are exempt from `-u`. The same handler is added in `Http3ApplicationProtocol`.
- **ADR-0182:** the `Authorization: PrivateToken` field is a credential until spent. The exchange log and trace dumps redact
  its value as they do `Bearer`, and BL-2749 adds the redaction test.

### 5. Errors the libraries return

`Surl.PrivacyPass` returns named results, never exceptions, for the reasons of decision 4 (`Malformed`, `WrongType`,
`UnknownKey`, `WrongChallenge`, `BadSignature`) and for issuance (`TruncatedRequest`, `UnsupportedType`, `UnknownKeyId`,
`BlindedMessageOutOfRange`). The HTTP server maps them to the statuses of decisions 3 and 4, one table in one place.
`Surl.Cryptography.BlindRsa` refuses a blind signature that fails the RSA check as RFC 9474 section 4.3 requires, and the issuer
answers that as `500` with the fixed text `issuance failed`.

### 6. Stand-in contract (ADR-0210 decision 6)

1. **Store.** One new in-memory `privacy-pass` store (ADR-0200) holds the spent set. Operations: `read_key` (the token key
   as base64url, its key ID, the type; all public), `list_spent` (the spent nonces as hexadecimal, oldest first, and the count),
   `forget_spent` (one nonce, so a test can spend a token twice on purpose), `mint_token` (a path, optionally a nonce as
   hexadecimal: returns a valid `Authorization` field value for that path's challenge, signed directly with the issuer's key
   with no HTTP exchange; the nonce is random unless `--privacy-pass-seed` is given, then derived, so a test can seed a token
   before it starts) and `clear` (empties the spent set). `mint_token` is the way an agent, which cannot do blind RSA, gets a
   token. Reset empties the set; snapshot keeps it and restore brings it back; neither touches the key (the key is
   configuration, as a served directory is). The private key is in no store, snapshot or operation result.
2. **Events.** The outer exchange is the HTTP server's normal exchange. One new event kind, `PrivacyPassEvent(long? ExchangeId,
   string Action, string Path, string KeyId, string Reason)`, is published with the exchange's id, for these actions:
   `ChallengeSent` (a `401` was answered; `Reason` empty), `TokenIssued` (a `TokenResponse` was returned), `IssuanceRefused`
   (`Reason`: `unsupported-media-type`, `truncated-request`, `unsupported-type`, `unknown-key-id`, `out-of-range`, `too-large`),
   `TokenAccepted` (the token was valid, unspent and the request served) and `TokenRefused` (`Reason`: one of decision 4's
   names, so a test sees why a token was judged as it was). No event holds the nonce, the blinded message, the signature, the
   token or any key but its public key ID (the nonce becomes visible only through `list_spent`). A spent-set change also
   publishes one `StoreChangedEvent` (`privacy-pass/spent/<n>`, as ADR-0212's `traces/12/3`). BL-2810 (decision 9) adds the
   record to `Surl.Protocol.Abstractions` and follows ADR-0171 so it reaches `Surl.Api`, `Surl.Mcp` and the control endpoint.
   Recording, assertions, `get_exchanges` and hooks subscribe to the one stream.
3. **Seed, reset, snapshot.** Seeded by `--privacy-pass-key` or `--privacy-pass-seed` (the key) and by `mint_token` (a token);
   there is nothing to `--seed` otherwise. Reset and snapshot as in item 1.
4. **Faults.** `delay`, `drop` and `error` with `path=` apply to the directory path, the issuer's request path and each chosen
   path, before the privacy pass handlers (a client sees a dropped connection, or a chosen status in place of the challenge, a
   token response or the served file). `refuse-login` applies to the issuer's request path when a login is configured (decision
   3). `out-of-space` does not apply. No new fault kind. Combined with a spent set, `error;path=/hello.txt;status=503` yields a
   `503` for a chosen path before the challenge, and the token is not spent (the handler never ran).
5. **Time and randomness.** The origin and issuer read no clock (RFC 9577 and 9578 have no expiry in the base format; the
   directory sets a fixed `Cache-Control`), so there is no `TimeProvider` use and no timestamp in a token. Randomness is the key
   generation and `mint_token`'s nonce, from an `IPrivacyPassRandom` of `Surl.PrivacyPass` (`NextBytes`) with a cryptographic
   default and a seeded implementation under decision 8. The client's nonce and blinding factor in a real flow belong to the
   client. RSA blind signing is deterministic, so a seeded issuer's responses are repeatable for repeatable requests.

### 7. The three hosts' reach and `--aihelp`

- `surl`: `--privacy-pass-issuer`, `--privacy-pass-issuer-path <path>`, `--privacy-pass-issuer-name <name>`,
  `--privacy-pass-key <file>`, `--privacy-pass-token-key <file>`, `--privacy-pass-seed <n>` and `--require-private-token <path>`
  (repeatable), each with its `OptionArgumentType` (the two key options are path members, classified in
  `CommandLinePathMembers.cs` and read through `ReadStartFile`; `--privacy-pass-key` has `ArgumentHoldsSecret`), categories
  `auth`, `http` and, for the seed, `testing`, and `-K` file lines of the same names. Refusals, all exit 2 (`FailedInit` or `CouldNotReadFile`), never echoing a key: `--privacy-pass-issuer-path` or `--privacy-pass-key` without `--privacy-pass-issuer`; `--privacy-pass-issuer-name` with neither `--privacy-pass-issuer` nor `--require-private-token`; `--privacy-pass-seed` without `--privacy-pass-issuer`; `--privacy-pass-key` together with `--privacy-pass-seed`; `--privacy-pass-token-key` together with `--privacy-pass-issuer`; `--require-private-token` with neither `--privacy-pass-issuer` nor `--privacy-pass-token-key`; a bad or overlapping path; a key that is not 2048-bit RSA; more than 64 paths. Without any `--privacy-pass-*` or `--require-private-token` option the HTTP servers get neither handler and
  answer byte for byte as before. `SURL_EXTENSIONS=0` does not turn these off (kind A, ADR-0210 decision 4).
- `Surl.Api`: `SurlServerOptions` members `PrivacyPassIssuer`, `PrivacyPassIssuerPath`, `PrivacyPassIssuerName`,
  `PrivacyPassKey` (the PEM text, so an in-memory test needs no file; passed through `ApiTestSeams.StartFiles`),
  `PrivacyPassTokenKey` (PEM or base64url text), `PrivacyPassSeed` and `RequirePrivateTokenPaths` (a list). Added, never
  repurposed; a null or misused value is an `ArgumentException`; no key is written to `Log`. A test reads the issuer's key
  through the `privacy-pass` store's `read_key` and mints a token with `mint_token`, or does the whole flow with
  `PrivacyPassTokenRequester`.
- `surl-mcp`: `start_server` takes the same through `arguments`, so no new tool; a `--privacy-pass-key` or `--privacy-pass-token-key`
  path is a local path `StartServerSafetyCheck` already classifies, `get_exchanges` shows the exchanges and the
  `PrivacyPassEvent`s, and the store tools reach `mint_token`. The origin opens no outbound connection and nothing widens, so
  no `--allow-non-loopback` rule is added.
- `--aihelp`: the `auth` topic gains the prose (BL-2752), with `http` and `testing` category pages listing the options; no new
  topic: Privacy Pass is a challenge scheme, not a protocol with a scheme. The example runs an issuer and a chosen path and
  shows `curl -i http://127.0.0.1:8080/hello.txt` getting the `401` challenge. No new `SurlExitCode` member.

### 8. Determinism and the loosening

- `--privacy-pass-seed <n>` (`SurlServerOptions.PrivacyPassSeed`, 0 to 2^63-1) makes the issuer key (unless
  `--privacy-pass-key` gives it) and `mint_token`'s nonces repeatable. It is not `--random-seed`: ADR-0124 decision 6 keeps keys
  and nonces off `IIdentifierRandom`. The seeded `IPrivacyPassRandom` is HMAC-SHA256 in counter mode over the seed and a label
  (`key`, `nonce`), one stream per label, as ADR-0211 decision 8. The key comes from `BlindRsa`'s seeded prime search over the
  `key` stream, so the same seed gives the same key, key ID and directory, and a test pins them. Key generation takes a fraction
  of a second to a few seconds, once at start; the tests that run it are few and marked so.
- A seeded key is guessable, so the option is a loosening and writes `warning: --privacy-pass-seed makes the Privacy Pass issuer
  key and minted tokens predictable` on standard error, a constant.
- Nothing else widens what a peer may do: the issuer signs only blinded values for a key it holds, and the origin refuses
  anything unproven. `mint_token` is a store operation of the host that started the instance (the test), not of a peer.

### 9. What this means for the chain

Each change is logged in the task:

- **BL-2746** also builds seeded RSA key generation and the type 2 parameters (salt 48, modulus 2048) and references nothing.
- **BL-2747** also builds the client side (`PrivacyPassTokenRequester`), `IPrivacyPassRandom` with its cryptographic and seeded
  implementations, and the key ID, and references `BlindRsa` only.
- **BL-2748** applies decision 3 (media types, statuses, the `-u` login on the request path, faults).
- **BL-2749** applies decision 4 (the challenge fields, the `401`, the order of checks, the spent set with its cap, the
  `ADR-0182` redaction and its test, the same handler in HTTP/3).
- **BL-2750** uses decision 7's names and refusals, and prints the key ID line.
- **BL-2751** names the `SurlServerOptions` members of decision 7.
- **BL-2752** puts the prose in the `auth` topic.
- **BL-2753** pins upstream curl's three requests.
- **Three tasks are filed:** the `privacy-pass` store, `PrivacyPassEvent` and its ADR-0171 reach (depending on BL-2749; BL-2751
  depends on it); `Surl.Cryptography.Voprf` (RFC 9497 mode `0x01` VOPRF on P-384 with SHA-384, RFC 9380 `P384_XMD:SHA-384_SSWU_RO_`,
  hand-built P-384 arithmetic on `BigInteger`, RFC 9497's test vectors); and token type 1 in `Surl.PrivacyPass` and the HTTP
  server (the type 1 `TokenRequest` and `TokenResponse` with its DLEQ proof, `--privacy-pass-type`, an issuer key of its own, the
  origin's private verification, which needs the issuer's secret key and so only an instance that is also the type 1 issuer).

## Consequences

Good:
- The whole flow a client takes (challenge, directory, issuance, redemption, double spend) runs against one instance on port 0,
  and every refusal has a named reason on the event stream, not in the answer.
- Each chosen path has its own challenge without any stored state, so a test checks that a token for one path opens no other.
- The seeded key and `mint_token` let a test, or an agent that cannot do blind RSA, start with a valid token.
- Nothing is added to a default run.

Costs and caveats:
- Only type 2 until the filed type 1 tasks land: a client asking for type 1 gets the `401` challenge for type 2 and a type 1
  `TokenRequest` is `400`.
- One key, one key ID per instance; rotation is a second instance.
- Tokens carry no expiry and are bound to no client; the spent set is per instance, in memory, capped at 100,000 and lost with the
  instance.
- The request path judging a `-u` login means an issuer with a login and an origin on the same instance use `Authorization` for
  two things on two different paths, which is intended.
- A seeded key is guessable and says so; seeded key generation costs time at start.
- Section numbers and a few field details (`not-before`, `issuer_name` and `origin_info` forms, error statuses) are fixed by
  BL-2747 and BL-2748 reading the RFC text; where one differs, the task corrects this ADR's Log first.

## Alternatives considered

- **Type 1 first or only.** Rejected: it needs a hand-built P-384, hash-to-curve and DLEQ proofs, and it cannot be checked
  without the issuer's secret, so an origin and issuer could never be apart. Type 2 needs RSA arithmetic the BCL's parameters
  already give and is publicly verifiable. Type 1 is not left out; it is the filed pair of tasks.
- **A random challenge per request.** Rejected: the origin would have to remember each challenge to check a token. A path-derived
  context is deterministic, stateless and still gives each path its own challenge.
- **An empty `redemption_context`.** Rejected: one token would open every chosen path.
- **Put the encodings and handlers in `Surl.Protocol.Http.UnitLibrary`.** Rejected: the encodings have their own formats and
  vectors, and ADR-0210 decision 3 sends a piece with its own format to a library beside the server.
- **An extended server on its own scheme.** Rejected: issuer and origin are `http` paths, an original server's answers.
- **Seed RSA by `--random-seed`.** Rejected: ADR-0124 decision 6.
- **Keep reasons in the `401`.** Rejected: nothing in RFC 9577 asks for them, and an event serves a test better.
- **Let the Curl port's Privacy Pass client be an `Integration` client.** Rejected: ADR-0210 decision 2, kind A.

## Log

- 2026-12-11 (BL-2747): RFC 9577 and RFC 9578 were downloaded as text from rfc-editor.org and read in full; their test vectors (RFC 9577 Appendix A.1 and A.2, RFC 9578 Appendix A.2, five issuance vectors) are replayed byte for byte by `Surl.PrivacyPass.UnitTests`. Where the text differs from this ADR, the RFC wins and the code follows it; decisions 3 to 5 are corrected as follows, and BL-2748 and BL-2749 apply the corrected values:
  - **Base64url is written with padding and quoted.** RFC 9577 sections 2.1.2 and 2.2.2 say the value "MUST include padding" and show `challenge="..."`, `token-key="..."` and `token="..."` in quotes; the Appendix A.2 headers are `PrivateToken challenge="AAIA...==", token-key="MIIB...AB"`. Decision 4 said unquoted and unpadded. `PrivateTokenHeaders` writes padded, quoted values with `, ` between parameters and `max-age` last (when given), and reads padded or unpadded, quoted or not. The directory's `token-key` is padded too (RFC 9578 section 4, Table 2).
  - **Issuance refusals are HTTP 422, not 400.** RFC 9578 section 6.2: an unsupported `token_type`, an unknown truncated key ID or a `blinded_msg` of the wrong size "MUST return an HTTP 422 (Unprocessable Content)". A body of the wrong length, an unsupported type and an unknown key ID are each 422; the media type (415), the body cap (413) and the method (405) are the server's own and stay. `IssuanceFault` names the cases; BL-2748 maps them to 422.
  - **`origin_info` keeps the port.** RFC 9577 section 2.1.1.1: a server name is an authority, "a hostname and optional port, where the port is implied to be 443 if missing". An origin on `127.0.0.1:8080` with `origin_info` of `127.0.0.1` would name port 443, so `TokenChallengeBuilder` keeps the lower-cased authority as the `Host` header gave it, for `issuer_name` and `origin_info` alike (decision 4 said without the port).
  - **The `redemption_context` is 0 or 32 bytes** as decided (the SHA-256 of the path); RFC 9577 allows a per-request random value or any 32-byte function, so a path hash is permitted. `max-age` is an optional `WWW-Authenticate` parameter; the origin sends none.
  - **`not-before`** is optional (RFC 9578 section 4); the directory is written without it and read with it.
  - **The key encoding** is the 342-byte RSASSA-PSS SubjectPublicKeyInfo with salt length 48, which RFC 9578 section 6.5 says must match the hash output size; `TokenKey` accepts only exponent 65537, so a trusted key from elsewhere with another exponent is refused.
  - **Section numbers** in the Oracle line are right: RFC 9577 sections 2.1, 2.2 and Appendix A, RFC 9578 sections 4, 6, 8.2.2 and Appendix A.2. RFC 9578 gives type 2's issuance request and response media types in section 8.3 (`application/private-token-request`, `application/private-token-response`), not section 5.
  - **Unverified:** the 422 for an `Accept` header the issuer cannot satisfy and the exact response for a wrong `Content-Type` are not in RFC 9578's text (only 422 for the three conditions above), so 415 stays Surl's choice. Pinned upstream curl was not run in BL-2747 (BL-2753 measures it).
- 2026-12-12 (BL-2748): the issuer is built as decided with these values. A blinded message not smaller than the modulus is 422 like the other three (RFC 9578 section 6.2 names only the size, but a value the signer cannot sign is the same unprocessable request). A Content-Type other than pplication/private-token-request, or an Accept that admits neither pplication/private-token-response, pplication/* nor */*, is 415 (Surl's choice). A body over 1 KiB is 413 (announced) or 413 once read through a 1 KiB cap (chunked); a body that is not 259 bytes is 422. A signature that fails RFC 9474's check is 500 with the text issuance failed. Every refusal carries a fixed text and no echo. The request path is after the routes, as the OTLP receiver's paths are; the directory is answered before the login by PrivacyPassDirectoryHandler. No event is published (BL-2810).
- 2026-12-12 (BL-2749): the origin is built as decision 4 says, with the BL-2747 corrections (padded, quoted base64url; `origin_info` and `issuer_name` keep the port). RFC 9577 section 2.1 was read again: it carries the challenge in `WWW-Authenticate` with the HTTP authentication framework's `401` and fixes no body, so the fixed text and `Cache-Control: no-store` stay Surl's choice. Where it sits: `PrivacyPassOriginHandler` is outside `PrivacyPassDirectoryHandler` and inside the compression, cookie and response-field handlers, and answers a chosen path itself - a fault rule's chosen error first (decision 6 item 4), then the token, then, for an accepted token, the answerer's steps past the fault rules (`AnswerPastChosenErrorAsync`: upload limit, routes, event streams, WebDAV, content store) as an anonymous caller, so the login is never asked on a chosen path (decision 4: exempt from `-u`) and no fault rule is applied twice. A request with no usable host (no `Host`, no `:authority`, or a name that is not a server name) is `400`, since the challenge needs it. The event is not built here: each decision is one exchange-log note naming the reason and never the token, and BL-2810 adds `PrivacyPassEvent` and the `privacy-pass` store over `PrivacyPassSpentTokens` (`Nonces()` oldest first, `Clear()`; `forget_spent` is BL-2810's to add). The options that build `PrivacyPassOriginRequirement` are BL-2750's.
- 2026-12-12 (BL-2750): the options are built as decision 7 says, with one refusal added: `--privacy-pass-token-key` without `--require-private-token` is exit 2, since it would do nothing. `--privacy-pass-seed` is also in the `security` category (a loosening). The key ID status line is upper-case hexadecimal, written after the `Listening on` lines; a `--privacy-pass-key` file is a PEM PKCS#8 or PKCS#1 key of 2048 bits and exponent 65537, and `--privacy-pass-token-key` a PEM `PUBLIC KEY` (the RSASSA-PSS token key encoding or a plain RSA key) or base64url of the DER.
- 2026-12-12 (BL-2810), decided by Claude under Stewart's delegation: the event and the store are built as decision 6 says, with these differences. The store is `privacy_pass`, not `privacy-pass`: a `StoreName` is snake_case, so a hyphen is refused. `PrivacyPassEvent.Action` is a `PrivacyPassAction` enum (`ChallengeSent`, `TokenIssued`, `IssuanceRefused`, `TokenAccepted`, `TokenRefused`) rather than a string. `TokenRefused` also has the reason `memory-full`, and `ControlEventJson` gains `action` and `key_id`. `mint_token` takes a required `host` besides `path` and the optional `nonce`, because the challenge names the host; it is a read operation (spends nothing), signs through the issuer's `TokenIssuer` with the blinding inverse 1 and no HTTP exchange, and is refused on an instance that is not an issuer. The nonce and salt come from an `IPrivacyPassRandom`: seeded by `--privacy-pass-seed` when given, else cryptographic. A spent token publishes `StoreChangedEvent` `Written` named `spent/<count>`; `forget_spent` publishes `Deleted`, `clear` and reset `Reset`, restore `Restored`. Snapshot keeps the spent set; reset empties it; none touches the key.
- 2026-12-12 (BL-2751), decided by Claude under Stewart's delegation: the host members are built as decision 7 says and follow BL-2735's Oblivious DoH pattern. SurlServerOptions has PrivacyPassIssuer, PrivacyPassIssuerPath, PrivacyPassIssuerName, PrivacyPassKey and PrivacyPassTokenKey (the two keys are in-memory PEM or base64url text, answered to the parser as the in-memory start files surl-api-privacy-pass-key.pem and surl-api-privacy-pass-token-key.pem; Surl.Api writes no file and no refusal echoes a key), PrivacyPassSeed (long?, warns on Log) and RequirePrivateTokenPaths (IList<string>, 64 at most counting other sources). start_server is unchanged and needs no StartServerSafetyCheck rule beyond what exists: a --privacy-pass-key or --privacy-pass-token-key path is already a path member checked against the roots (BL-2750), and --privacy-pass-seed is not a path and widens only what the issuer's own key is guessable for, so over MCP it is allowed as --odoh-seed and --oauth2-seed are, warned on the log. The tests prove challenge, token request, redemption once and replay refused through the fake listener, and mint_token redemption, spent listing and forgetting.
- 2026-12-12 (BL-2812), decided by Claude under Stewart's delegation: token type 1 (private verification, RFC 9578 section 5 over RFC 9497's VOPRF(P-384, SHA-384)) is built with these values. `Surl.PrivacyPass` references `Surl.Cryptography.Voprf` (ADR-0002 row amended). Wire: `TokenRequest` 52 bytes (type, truncated key ID, 49-byte blinded element), `TokenResponse` 145 bytes (evaluated element and a 96-byte DLEQ proof), `Token` 146 bytes (type, nonce, challenge digest, key ID, 48-byte authenticator); the token key is the 49-byte compressed `pkI`, key ID the SHA-256 of it (section 8.2.1), the issuer key `DeriveKeyPair(seed, "PrivacyPass")` (section 5.5). Tests replay RFC 9578 Appendix A.1 vectors 1 to 5 byte for byte (request, finalized token, evaluated element, the vector response's proof through the requester, acceptance by the checker) and the Voprf library keeps its RFC 9497 A.4.2 VOPRF vectors. Options: `--privacy-pass-type <1|2>` is repeatable and none means type 2 only (defaults keep today's behaviour); type 1 needs `--privacy-pass-issuer` (only the issuer's secret key checks a type 1 token, so there is no type 1 origin elsewhere) and is refused with `--privacy-pass-token-key`; `--privacy-pass-key` needs type 2 among the types. Beyond ADR-0224's list, `--privacy-pass-voprf-key <file>` holds the type 1 secret key as 96 hexadecimal digits (a refusal names the file, never its content or the key; it needs type 1 and is refused with `--privacy-pass-seed`); with the seed the type 1 key and proof randomness come from the seeded streams `voprf-key` and `voprf-proof`; otherwise they are random, and a key not from a file writes `privacy pass issuer type 1 key id <hex>`. With both types the origin sends one `WWW-Authenticate` challenge and one ChallengeSent event per type (type 2 first) and accepts either token once, the issuer endpoint dispatches by the request's `token_type`, and the directory lists both keys. Every issuance refusal is 422 (section 5.2); redemption refusals keep type 2's named reasons. `PrivacyPassIssuerEndpoint.Issuer` and `PrivacyPassOriginRequirement.TokenKey` are now nullable (a type 1 only instance has no RSA key). The `privacy_pass` store's `read_key` also reports `voprf_token_type`, `voprf_key_id` and `voprf_token_key`, and `mint_token` takes an optional `type` (default: 2 when served, else 1). `Surl.Api` gains `PrivacyPassTypes` and `PrivacyPassVoprfKey` (in-memory, never in an argument or error). Pinned upstream curl 8.21.0 posting a type 1 request and redeeming is an Integration case.
