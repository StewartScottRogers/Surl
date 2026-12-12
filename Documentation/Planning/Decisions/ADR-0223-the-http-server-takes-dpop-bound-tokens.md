# ADR-0223 — The HTTP server takes DPoP-bound tokens (RFC 9449)

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2738, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3,
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (decision 4 faults; decision 6: secrets and nonces are never seeded from
  `IIdentifierRandom`), [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md)
  (a new event kind), [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store keyed by name),
  [ADR-0211](ADR-0211-the-oauth-2-0-and-openid-connect-provider.md) (the provider, its token endpoint and token book, the
  Bearer login this ADR sits beside, the seeded-random model) and
  [ADR-0224](ADR-0224-the-privacy-pass-issuer-and-origin.md) (the shape followed).
- **Amends:** ADR-0002 decision 3's table (two rows; see decision 1), and ADR-0182 by one field (decision 9).
- **Acted on by:** BL-2739 (the checker), BL-2740 (the HTTP server), BL-2741 (options), BL-2742 (`Surl.Api` and `surl-mcp`),
  BL-2743 (`--aihelp`), BL-2744 (upstream curl pin) and the two tasks this ADR files: BL-2823 (the `dpop` store and
  `DpopEvent`) and BL-2822 (the provider issues DPoP-bound tokens).
- **Oracle:** the specification, kind A under ADR-0210: RFC 9449 (OAuth 2.0 Demonstrating Proof of Possession), with RFC 7638
  (thumbprints, in `Surl.Jose`), RFC 7515 and 7518 (JWS), RFC 6750 (the `WWW-Authenticate` field's shape) and RFC 3986 section 6.2
  (URI normalization). **Read status:** the RFC text was fetched from `https://www.rfc-editor.org/rfc/rfc9449.txt` on 2026-12-11
  through the lane's web-fetch tool, which returns a model's summary of the page, not the bytes. Section numbers and facts below
  marked "(read)" were in that summary; those marked "(unverified)" were not, and BL-2739 (the checker) and BL-2740 (the
  answers) each read the RFC text again and correct this ADR's Log if one differs. Read: 4.2 (the proof's syntax), 4.3 (the
  checks), 6.1 (`cnf.jkt`), 7.1 (the `DPoP` scheme and `WWW-Authenticate`), 7.2 (a bound token as Bearer is rejected), 8 and 9
  (nonces; `use_dpop_nonce`; the resource server's is `401`), 11.1 (replay). Unverified: 5 and 5.2 (the token request and the
  refresh token's binding), 8.2 (a fresh nonce on a success), 4.3's exact order and the wording of the `algs` parameter.
  **Update (BL-2739, 2026-12-11): every "unverified" item above was read from the RFC text itself; the Log says what it settled and what it corrected.** Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read
  2026-12-11) has `--oauth2-bearer` and no `--dpop`; decision 8 says how a test pins what it can still send.

## Context

The book's `dpop-bind-a-token-to-a-key` recipe, with its C# and agent twins, wants a resource server that takes a token only
as `Authorization: DPoP <token>` with one valid `DPoP` proof for that request, that refuses a replayed proof, and that can
demand a server nonce. In the book's repro, `Authorization: DPoP t0ken` is answered `401` because `surl` takes tokens only as
Bearer. Read from source on 2026-12-11:

- A `--user :<token>` account holds a Bearer token as a SHA-256 only (ADR-0132 amendment 3, `AccountBook.CheckBearerToken`). A
  request's login is judged by the connection's `IHttpAuthenticationSession` (`Surl.Protocol.Abstractions`), which gets the
  request's method and fields. `OpenIdProviderAuthenticationSession` already wraps it for ADR-0211's Bearer tokens, so a second
  wrapper is the established seam, applied once for HTTP/1.x and HTTP/2 and once in the HTTP/3 path (ADR-0189, ADR-0209).
- `Surl.Authentication.UnitLibrary` is in `ProtocolIsolationTests`' list of projects no protocol server may reference
  (`ForbiddenProtocolReferences_OtherProject_IsForbidden`). The HTTP server reaches authentication only through the contracts in
  `Surl.Protocol.Abstractions`. The planning put the checker in `Surl.Authentication`, which the HTTP server therefore could not
  call, and ADR-0211 already added a horizontal library for the same reason (`Surl.OpenIdProvider`).
- `Surl.Jose` (BL-2624, ADR-0211) signs and verifies RS256, PS256 and ES256, reads and writes a JWK, computes the RFC 7638
  thumbprint, signs with a `typ` header (`dpop+jwt` is its example) and reads a header unverified. It has no EdDSA, ES384 or
  ES512.
- ADR-0211's token book holds an opaque token by its SHA-256 with a client or account principal and an expiry on the injected
  `TimeProvider`; JWT access tokens are BL-2633. A token carries no key binding today.
- ADR-0124 decision 6 keeps secrets and nonces off `IIdentifierRandom`; ADR-0211 decision 8 and ADR-0224 decision 8 answer that
  with a purpose-built random interface with a cryptographic and a seeded implementation and a loosening for the seed.

## Decision

### 1. Placement (kind A, one new horizontal library)

- `Protocols/Http/Surl.Dpop.UnitLibrary` and `.UnitTests` (BL-2739, **replacing the planning's `Surl.Authentication`**): the
  proof checker `DpopProofChecker`, the replay set `DpopReplaySet`, the nonce source `DpopNonceSource` with `IDpopRandom` (a
  cryptographic implementation and a seeded one), the `WWW-Authenticate` values, and the `htu` normalization. It references
  `Surl.Jose.UnitLibrary` only, reads no socket and no file, and takes the clock as a `TimeProvider`. A protocol server and
  `Surl.OpenIdProvider` may reference it.
- **ADR-0002 decision 3's table** gains the row `Surl.Dpop.UnitLibrary (ADR-0223)` | `Surl.Jose.UnitLibrary`, and
  `Surl.OpenIdProvider.UnitLibrary`'s row gains `Surl.Dpop.UnitLibrary` (for the token endpoint's proof, BL-2822). BL-2739 adds
  `Dpop` to `ProtocolIsolationTests`' allowed-reference map and its test data in the same diff.
- The HTTP server (BL-2740) wraps the connection's session in `DpopAuthenticationSession`, applied in the same two places as
  `OpenIdProviderAuthenticationSession`, so HTTP/1.x, HTTP/2 and HTTP/3 take DPoP alike. With no DPoP option the wrapper is not
  added and every answer is byte for byte as before.

### 2. The opt-in and the options (BL-2741)

Off until `--dpop-required` is given. Added, never repurposed:

| Option | Grammar | Default | Refused when |
| --- | --- | --- | --- |
| `--dpop-required` | flag | off | no token to take is configured: no `--user :<token>` account and no OAuth 2.0 provider (`--oauth2-client` or `--oauth2-public-client`), since there would be nothing to bind (exit 2, `FailedInit`) |
| `--dpop-bind <jkt>` | repeatable, at most 16; 43 characters of base64url (an unpadded SHA-256, RFC 7638) | none | without `--dpop-required`; not 43 base64url characters |
| `--dpop-nonce` | flag | off | without `--dpop-required` |
| `--dpop-nonce-lifetime <seconds>` | integer 1 to 86400 | `300` | without `--dpop-nonce`; outside the range; not a number |
| `--dpop-iat-window <seconds>` | integer 1 to 3600 | `300` | without `--dpop-required`; outside the range; not a number |
| `--dpop-alg <name>` | repeatable; `ES256`, `PS256` or `RS256`, compared ordinally | all three | without `--dpop-required`; any other name, including `none`, `HS256` and `EdDSA` |
| `--dpop-seed <n>` | integer 0 to 2^63-1 | none | without `--dpop-nonce`; a **loosening** (decision 8) |

- **What `--dpop-required` changes.** Every token the server takes, whether a configured `--user :<token>` or one the provider
  issued, is taken only as `Authorization: DPoP <token>` with one valid proof. A Bearer token is refused (decision 4). Other
  logins (Basic, Digest, NTLM, Negotiate, a client certificate) are judged as before, still offered, and a `401` lists them as
  before; the `Bearer` challenge is replaced by the `DPoP` one.
- **`--dpop-bind <jkt>`** names the thumbprint of the key every configured `--user :<token>` token is bound to: the proof's key
  must have that thumbprint (RFC 9449 section 6.1, 4.3's last check). Given more than once, a proof by any named key is
  accepted. With none, a configured token is bound to no key and any key's valid proof is taken, which still proves possession of
  some key. Per-token binding of configured tokens is not offered: a test wanting two tokens bound to two keys uses the
  provider (BL-2822), where a token's binding is data, or two instances. A provider-issued token is bound to the key of the
  proof sent with its token request (decision 5); `--dpop-bind` does not affect it.
- **`-K` file lines** of the same names. `--dpop-required` and the others sit in categories `auth` and `http`, and
  `--dpop-seed` also in `testing`. Each option has its `OptionArgumentType` (`--aihelp` completeness tests).
- `SURL_EXTENSIONS=0` does not turn these off (kind A, ADR-0210 decision 4).

### 3. The proof checks (BL-2739)

`DpopProofChecker.Check(DpopProofRequest, TimeProvider-derived now) -> DpopProofResult` takes the `DPoP` field values (the
checker is told how many there were), the request method, the request URI (scheme, authority, path), the access token or
`null`, whether and which nonce to demand, and returns the key's RFC 7638 thumbprint when valid, or one named reason. The checks
run in this order, so a test sees a deterministic reason (RFC 4.3 allows any order, read; this order is Surl's):

1. **Exactly one `DPoP` field** (`proof-missing`, `proof-repeated`) and a single well-formed JWS, at most 4096 characters
   (`proof-malformed`, `proof-too-large`).
2. **Header:** `typ` is `dpop+jwt` (`wrong-type`); `alg` is in the allowed list (`algorithm-not-allowed`, which covers `none`,
   every symmetric algorithm and an unknown one); `jwk` is present and a public key (`jwk-missing`, `jwk-malformed`), with none
   of the private members `d`, `p`, `q`, `dp`, `dq`, `qi`, `oth`, `k` (`private-key`), of a kind the `alg` needs.
   RSA keys under 2048 bits are `weak-key`; an EC key must be P-256.
3. **Signature** verifies with the embedded key, through `Jws.Verify` (`bad-signature`).
4. **Claims:** `jti` a string of 1 to 256 characters, `htm` a string, `htu` a string, `iat` an integer number (`claim-missing`,
   `claim-malformed`).
5. **`htm`** equals the request method, compared ordinally and case-sensitively (`method-mismatch`).
6. **`htu`** equals the request URI without query and fragment (`uri-mismatch`). Both are normalized by RFC 3986 sections 6.2.2
   and 6.2.3 as RFC 9449 says to (read): scheme and host lowercased, the default port (80 for `http`, 443 for `https`) dropped,
   an empty path as `/`, percent-encodings of unreserved characters decoded and the others uppercased, dot segments removed. The
   authority is the one the client addressed (the `Host` field, or `:authority` over HTTP/2 and HTTP/3), the scheme the one the
   connection really used. A `Host` a peer chooses can only make its own proof match its own request, which is the claim being
   proven; there is no per-instance public-URL option.
7. **`nonce`**, when nonces are on: absent or not the current one is `nonce-required` and the answer is `use_dpop_nonce`
   (decision 6). With nonces off a `nonce` claim is ignored.
8. **`iat`** is within `--dpop-iat-window` seconds of the injected clock, past or future (`iat-too-old`, `iat-in-the-future`).
9. **`ath`**, always required on a resource request: `ath` equals the base64url of the SHA-256 of the token's ASCII bytes
   (`ath-missing`, `ath-mismatch`). A token request to the provider (BL-2822) carries no token and so no `ath`.
10. **`jti` unused**, then remembered (`jti-replayed`). A proof is recorded only when checks 1 to 9 passed, so a refused proof
    does not burn its `jti`.

The remembered set (RFC 11.1, read: servers keep `jti` for the acceptance window) is `DpopReplaySet`, per instance with no
static state: the SHA-256 of each `jti`, never the `jti`, each with its expiry, which is `iat` plus the window (after that the
`iat` check would refuse the proof anyway, so forgetting is safe). Expired entries are purged on each insertion. The set holds at
most 10000 entries; at the cap with none expired, a new proof is refused `replay-set-full` rather than letting an old `jti` be
evicted and replayed. A test that needs more sets a shorter window or resets. Reset empties the set and starts the nonce stream
over (decision 7).

**Token key binding** (check 12 in RFC 4.3, read): the checker returns the thumbprint and the HTTP server compares it with the
token's `jkt` (decision 4's `invalid_token`). It does not belong in the checker, which does not know tokens.

### 4. The resource answers (BL-2740)

`DpopAuthenticationSession` judges a request that needs a login:

1. `Authorization` is not the `DPoP` scheme: if it is `Bearer`, the answer is `invalid_token` (below); anything else goes to the
   inner session as before; no `Authorization` goes to the inner session, whose challenges gain the `DPoP` one (no `error`
   parameter, RFC 6750 section 3.1's rule for a request with no credentials).
2. Run `DpopProofChecker`. A refused proof is `invalid_dpop_proof`, except `nonce-required`, which is `use_dpop_nonce`.
3. Hand the inner session the same request with `Authorization: Bearer <token>`. The inner session (the account book, then the
   provider's token book, ADR-0211 decision 2) says whether the token is live. A token it refuses is `invalid_token`.
4. If the token is bound (a provider token with `jkt`, or a configured token with `--dpop-bind`), the proof key's thumbprint
   must match; a mismatch is `invalid_token` (RFC 4.3, read: the bound key must be the proof's). A provider token bound to a key
   is never accepted without a proof, nor as Bearer (RFC 7.2, read).
5. A live, bound-correctly token is a login: `LoginJudgedEvent` with `Mechanism` `dpop`, never the token, the proof or the
   thumbprint in `Account`; `refuse-login` still applies.

The answers are exactly these, each `401` and each with `Content-Length: 0` and no other body. `<algs>` is the allowed names
sorted ordinally and joined by single spaces (`ES256 PS256 RS256` by default; one name when `--dpop-alg` names one):

| When | `WWW-Authenticate` | Other field |
| --- | --- | --- |
| no `Authorization` | `DPoP algs="<algs>"` | |
| `Authorization: Bearer ...`, or an unknown, expired, revoked or wrongly bound `DPoP` token | `DPoP error="invalid_token", algs="<algs>"` | |
| a missing, repeated or refused proof | `DPoP error="invalid_dpop_proof", algs="<algs>"` | |
| nonces on, and the proof's `nonce` absent, stale or wrong | `DPoP error="use_dpop_nonce", algs="<algs>"` | `DPoP-Nonce: <nonce>` |

No `error_description` (as ADR-0211 and RFC 6750 allow). No `realm`. The exact field-value text and parameter order
(`error` before `algs`) are Surl's: RFC 9449 shows `error` and an `algs` parameter in its examples but does not fix an order
(read verbatim by BL-2739: the figures put `error` before `error_description` before `algs`, so Surl's order matches them; BL-2740 pins the bytes). A proof for a status other than the
login's is never needed: a success is `200` as the content store answers, with no `DPoP-Nonce` unless decision 6 says.
When a connection has more than one `Authorization` field the first is judged, as for Bearer today.

### 5. The provider issues bound tokens (BL-2822, deferred behind BL-2740)

In, not later, but built after the resource side, because the resource side alone serves `--user :<token>`:

- A token request to the provider's token endpoint that carries one `DPoP` header is checked by the same checker (method `POST`,
  the endpoint's URL as `htu`, no `ath`). A valid proof makes the answer `"token_type":"DPoP"`, and the token book records the
  proof key's thumbprint as the token's `jkt`; a JWT access token (BL-2633) carries `"cnf":{"jkt":"..."}` (RFC 6.1, read). An
  invalid proof is `400` with `{"error":"invalid_dpop_proof"}` (RFC 9449 section 5 and RFC 6749 section 5.2, read verbatim by BL-2739). With nonces on and no valid nonce the answer
  is `400` `{"error":"use_dpop_nonce"}` with a `DPoP-Nonce` field (RFC 8, read; the authorization server's is `400`, the resource
  server's `401`).
- **Two nonce streams.** The authorization server's and the resource server's nonces are different values and are not
  interchangeable (RFC 9, read): `DpopNonceSource` has one stream per label, `as` and `rs`.
- A token request with no `DPoP` header gets a Bearer token, unbound. Under `--dpop-required` it is then taken only with a proof
  of any key (decision 2). A refresh token of a public client is bound to the key too (RFC 9449 section 5, read verbatim: the sentence is in section 5 itself; its 5.2 is client registration metadata, see the Log); the refresh grant's
  proof must be by that key. A confidential client's refresh token is not bound.
- `--dpop-required` is what turns this on: with it the provider honours a `DPoP` header on the token request. Without it the
  header is ignored as an unknown field and nothing changes.

### 6. Nonces (BL-2739, BL-2740)

- `--dpop-nonce` makes the resource server demand a nonce. The current nonce is 16 bytes from the `rs` stream as 22 characters
  of base64url (unpredictable, `1*NQCHAR`, RFC 8.1, read). It is issued on the first demand and lives `--dpop-nonce-lifetime`
  seconds on the injected `TimeProvider`; after that a proof carrying it gets `use_dpop_nonce` with the next one. Only the
  current nonce is accepted. A nonce is not tied to a client, so any proof carrying it passes check 7, and the replay set still
  refuses a reused `jti` (RFC 11.1, read).
- `DPoP-Nonce` is sent on the `use_dpop_nonce` answer and nowhere else; there is no fresh nonce on a success (RFC 8.2 allows
  it, read verbatim by BL-2739; leaving it out keeps a repeatable test simple). The `dpop` store's `rotate_nonce` (decision 7) ends the
  current nonce at once, so a test provokes a second `use_dpop_nonce`.
- A response carrying `DPoP-Nonce` is not cacheable by anything between; `surl` sends `Cache-Control: no-store` on it.

### 7. Stand-in contract (ADR-0210 decision 6)

1. **Store.** One new in-memory `dpop` store (ADR-0200). Operations: `read_state` (whether nonces are on, the window, the allowed
   algorithms, the number of remembered `jti` values and nonces issued; never a nonce), `list_proofs` (each remembered `jti` as
   its SHA-256 in hexadecimal with its expiry and thumbprint, oldest first), `forget_proof` (one by its SHA-256, so a test replays
   a proof on purpose), `rotate_nonce` (ends the current resource nonce), `clear` (empties the set). Reset empties the replay
   set, discards the current nonces and **restarts each nonce stream at its first value**, so a seeded test gets the same
   nonces again; snapshot keeps the set, the current nonces and each stream's position, and restore brings them back. The
   options are configuration, as a served directory is, and no reset changes them. `--dpop-bind` thumbprints are public and are in
   `read_state`.
2. **Events.** The outer exchange is the HTTP server's normal exchange. One new event kind, `DpopEvent(long? ExchangeId, string
   Action, string Path, string Thumbprint, string Reason)`, is published with the exchange's id for: `ProofAccepted` (`Reason`
   empty), `ProofRefused` (`Reason`: one of decision 3's names, so a test sees why a proof was judged as it was), `TokenRefused`
   (`Reason`: `bearer-not-allowed`, `token-unknown`, `token-expired`, `token-key-mismatch`), `NonceIssued` and `TokenBound` (the
   provider bound a token; `Thumbprint` is the key's). No event holds a proof, a token, a nonce, a `jti` or a signature
   (`Thumbprint` is a public key's hash, the one value a test needs to write `--dpop-bind`). A change to the replay set also
   publishes one `StoreChangedEvent` (`dpop/proofs/<n>`, as ADR-0212's `traces/12/3`). BL-2823 adds the record to
   `Surl.Protocol.Abstractions` and follows ADR-0171 so it reaches `Surl.Api`, `Surl.Mcp` and the control endpoint. Recording,
   assertions, `get_exchanges` and hooks subscribe to the one stream. Until BL-2823 lands, BL-2740 publishes the exchange and the
   `LoginJudgedEvent` only.
3. **Seed.** There is nothing to seed except nonces (`--dpop-seed`, decision 8) and, in BL-2822, tokens through ADR-0211's
   `oauth2` store `mint_token`, which BL-2822 extends with an optional `jkt`, so a test starts with a bound token and
   builds only the proof.
4. **Faults.** `delay`, `drop` and `error` with `path=` apply first, to every path as ADR-0124 decision 4 says, so a client
   sees a dropped connection, a delay or a chosen status in place of the `401` or the file; a proof so refused is not judged and
   its `jti` is not remembered (the handler never ran). `refuse-login` applies to a valid DPoP login as to a Bearer one.
   `out-of-space` does not apply. No new fault kind.
5. **Time and randomness.** The `iat` window, the `jti` expiry and the nonce lifetime use the injected `TimeProvider`; nothing
   sleeps. Randomness is the nonce, from `IDpopRandom` (decision 8), never from `IIdentifierRandom` (ADR-0124 decision 6).
   Proof signatures are the client's. A test moves the clock with the fake `TimeProvider` to age a proof or a nonce.

### 8. Determinism, loosening and the three hosts

- `--dpop-seed <n>` (`SurlServerOptions.DpopSeed`) makes the nonces repeatable: the seeded `IDpopRandom` is HMAC-SHA256 in
  counter mode over the seed and the label (`as`, `rs`), one stream per label (as ADR-0211 decision 8). It is **not**
  `--random-seed`. A seeded nonce is guessable, but a nonce only limits replay and is not a secret credential, so this is a
  **loosening** only in the narrow sense of making a server-issued value predictable: the option writes the constant line
  `warning: --dpop-seed makes the DPoP nonces predictable` on standard error. Nothing else widens what a peer may do: the
  options only tighten what a token needs.
- **`surl`**: the options of decision 2, with their refusals, all exit 2, never echoing a token or a proof.
- **`Surl.Api`**: `SurlServerOptions` members `DpopRequired` (`bool`), `DpopBind` (a list of thumbprints), `DpopNonce` (`bool`),
  `DpopNonceLifetimeSeconds` (`int`), `DpopIatWindowSeconds` (`int`), `DpopAlgorithms` (a list of names) and `DpopSeed`, added
  and never repurposed; a null or misused value is an `ArgumentException`, composed as the option (BL-2742). A test builds a
  proof with the BCL's `ECDsa` (or through `Surl.Jose`, which `Surl.Api` already ships beside the provider), sends it through
  the fake listener, is served, replays it and reads `invalid_dpop_proof`; the `dpop` store reaches the rest.
- **`surl-mcp`**: `start_server` takes the same through `arguments`, so no new tool; `get_exchanges` shows the `401` and its
  `WWW-Authenticate`, and (BL-2823) the `DpopEvent`s; the store tools reach the `dpop` store. The server opens no outbound
  connection and nothing widens, so no `--allow-non-loopback` rule is added.
- **`--aihelp`**: the `auth` topic gains the prose (BL-2743), with `http` and `testing` pages listing the options; no new topic,
  since DPoP is an authentication scheme, not a protocol with a scheme, and no new `SurlExitCode` member. The example shows
  `curl --oauth2-bearer t0ken` refused with `WWW-Authenticate: DPoP error="invalid_token", algs="ES256 PS256 RS256"`.

### 9. Upstream curl (BL-2744) and the exchange log

Upstream curl 8.21.0 has no `--dpop` and cannot compute a proof, but it sends what a test builds: `curl --oauth2-bearer t0ken
<url>` (the Bearer refusal), and `curl -H "Authorization: DPoP t0ken" -H "DPoP: <proof>" <url>` where the test signs the proof
in C# for that request's method, the URL curl is given and the token. BL-2744 records each exchange with
`Record-CurlExchange.ps1` first and pins the `401` `WWW-Authenticate` byte for byte, the `200` and the replay refusal as
`Integration` tests with the pinned build. The proof's `htu` is the exact URL curl is given (its host as typed, default port
omitted), the one case where curl's own request decides a value. No byte `surl` sends beyond what RFC 9449 fixes is pinned in
advance. The Curl port's client is never a client here (ADR-0003, ADR-0210 decision 2).

ADR-0182 gains a field: the exchange log and trace dumps withhold the `DPoP` request field's value as they withhold
`Authorization`, because a proof is a credential for its method, URL and token until its `iat` window ends. BL-2740 states the
amendment in its own diff and tests it.

### 10. What this means for the chain

Each change is logged in the task:

- **BL-2739** builds `Surl.Dpop.UnitLibrary`, not a part of `Surl.Authentication`, with decisions 3 and 6's checker, replay set
  and nonce source, `IDpopRandom`, and the isolation-test row.
- **BL-2740** applies decision 4, the redaction of decision 9, the login mechanism `dpop` and `Cache-Control: no-store` with a
  nonce, in HTTP/1.x, HTTP/2 and HTTP/3.
- **BL-2741** uses decision 2's names, grammar and refusals.
- **BL-2742** names decision 8's members; **BL-2743** puts the prose in the `auth` topic; **BL-2744** pins decision 9's requests.
- **Two tasks are filed:** BL-2823 (the `dpop` store, `DpopEvent`, its ADR-0171 reach; BL-2742 depends on it), and BL-2822 (decision
  5: the provider's DPoP-bound tokens, `cnf.jkt`, the `jkt` of `mint_token`, the authorization-server nonce).

## Consequences

Good:
- A client's whole DPoP flow, its proof, its replay and its nonce retry, runs against one instance on port 0, and every refusal
  has a named reason on the event stream, never in the answer.
- Only one wrapper is added to the connection's session, in the places the Bearer wrapper already is, so three HTTP versions
  take DPoP with one change.
- The checker is a horizontal library with no network, tested with proofs built from the BCL's keys, never a client's output.
- A configured `--user :<token>` becomes a DPoP resource server with one flag.
- Nothing is added to a default run.

Costs and caveats:
- Only ES256, PS256 and RS256 until `Surl.Jose` grows more (EdDSA, ES384 and ES512 are RFC 9449 permitted and `algs` lists
  what is accepted). A client signing with another is `algorithm-not-allowed`, a named reason and not a crash.
- The checker is not in `Surl.Authentication`, which the planning named: a protocol server cannot reference it.
- The replay set is bounded: at 10000 live proofs a new one is refused. That is a deliberate trade for never evicting a `jti`.
- `htu` follows the `Host` the client addressed; a proxy that rewrites `Host` breaks a proof, as it should.
- The RFC text was read verbatim by BL-2739 (see the Log); only the byte-for-byte `WWW-Authenticate` text is left to BL-2740.

## Alternatives considered

- **The checker in `Surl.Authentication`** (the planning): refused, because `ProtocolIsolationTests` forbids a protocol server
  referencing it and adding a seam in `Surl.Protocol.Abstractions` for one checker moves more than a library does.
- **A DPoP-bound token as a new account kind**: refused; the wrapper reuses the account book and the token book unchanged.
- **Per-token thumbprints on the command line**: refused for the grammar they cost; the provider binds by data.
- **Evicting the oldest `jti` at the cap**: refused; it makes replay possible by flooding. A refusal is loud and safe.
- **A fresh `DPoP-Nonce` on every success** (RFC 8.2): left out to keep a repeatable test simple; `rotate_nonce` covers a retry.
- **Accepting Bearer for an unbound token under `--dpop-required`**: refused; the book's recipe wants the scheme enforced, and
  the Bearer way is the default without the option.

## Log

- 2026-12-11: Decided in BL-2738. The RFC text was fetched through a summarising web tool; unverified items are marked above.
- 2026-12-11 (BL-2739): RFC 9449 and RFC 7638 were downloaded as text from rfc-editor.org and every point marked unverified was read. Settled:
  - Section 4.3 lists 12 checks and ends "These checks may be performed in any order", so decision 3's order is Surl's. Check 12's second bullet (the token's key
    equals the proof's) is the one the HTTP server does with the thumbprint. Check 11 allows a server-managed timestamp in the nonce in place of `iat`; Surl uses `iat`.
  - Section 5 holds the token request text: an invalid proof is an RFC 6749 section 5.2 error with `invalid_dpop_proof` (so `400`), `token_type` `DPoP` is required on a bound
    token, and the refresh-token binding for public clients and its absence for confidential clients are paragraphs of section 5. **Correction:** the ADR cited "RFC 5.2" for the
    refresh binding. RFC 9449's section 5.2 is "Client Registration Metadata": `dpop_bound_access_tokens`, a boolean, and when true the authorization server MUST reject token
    requests without a `DPoP` header. BL-2822 may offer it per client; it is not decided here. Section 5.1 is the `dpop_signing_alg_values_supported` metadata.
  - Section 8.2: a `DPoP-Nonce` on a `200` is a MAY ("a more efficient manner"), and responses carrying it "should be uncacheable". Decision 6 stands. Section 11.3 says a
    server MUST NOT accept a proof without `nonce` once a nonce was provided; decision 3 check 7 does that.
  - Section 7.1 figures 15 and 16: `WWW-Authenticate: DPoP algs="ES256 PS256"` and `DPoP error="invalid_token", error_description="...", algs="ES256"`; `algs` is a
    space-delimited list in quotes, `error_description` MAY be left out. Decision 4's table is consistent. Section 9: the resource server's `use_dpop_nonce` is `401` with
    `DPoP-Nonce` (figure 24). Section 7.2 figures 17 to 19 show Bearer and DPoP challenges together; only BL-2740 needs them.
  - Section 12 is IANA only: it registers `DPoP` the token type and scheme, `invalid_dpop_proof`, `use_dpop_nonce`, the `dpop_jkt` parameter, `DPoP` and `DPoP-Nonce` header
    fields, the `dpop+jwt` media type, the `jkt` confirmation method and the `nonce` claim. Nothing in decisions 1 to 10 changes.
  - Section 4.2: `typ` must be `dpop+jwt`; the JWK must not hold a private key; `jti` should carry 96 bits and section 11.1 says to reject unnecessarily large `jti` values or
    store a hash (decision 3 does both: 1 to 256 characters, the SHA-256 kept). Section 4.1's `DPoP` value is `token68`; the figure 2 proof (`iat` 1562262616) and figure 13
    proof (`ath` of `Kz~8mXK1EalYznwH-LC-1fBAo.4Ljp~zsPE_NeO.gxU`, `iat` 1562262618) are replayed byte for byte by `DpopProofCheckerTests`, with the thumbprint
    `0ZcOCORZNYy-DWpqq30jZyJGHTN0d2HglBV3uiguA4I` of figure 8. RFC 7638 section 3.1's thumbprint (`NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xs`) is replayed in
    `Surl.Jose.UnitTests`, which computes thumbprints.
  - Built by BL-2739 beyond decision 3's list: the reason `jwk-wrong-kind` (an `alg` whose key kind differs from the `jwk`'s), a `crit` header is `proof-malformed`, a
    non-string `ath` or `nonce` claim is `claim-malformed` even with nonces off, `htu` is compared after RFC 3986 normalization and the request side takes the request
    target with its query and fragment cut, `iat` must be an integer, and the policy window is 1 to 3600 seconds.
- 2026-12-11 (BL-2740): Built decision 4 in `Surl.Protocol.Http.UnitLibrary`: `DpopRequirement`, `DpopAuthenticationSession` (outside `OpenIdProviderAuthenticationSession`), `HttpAuthenticationVerdict.ResponseFields` for `DPoP-Nonce` and `Cache-Control: no-store`. RFC 9449 text re-read: figure 15 is `DPoP algs="ES256 PS256"` (Surl's value is byte-identical with `--dpop-alg ES256 --dpop-alg PS256`), figure 16 `DPoP error="invalid_token", error_description="...", algs="ES256"` (Surl omits the optional description) and figure 24 `use_dpop_nonce` with `DPoP-Nonce` (Surl adds `algs`, which section 7.1 allows). Decided by Claude under Stewart's delegation: (1) the `401` keeps ADR-0186's fixed text body, like every other 4xx, in place of the `Content-Length: 0` decision 4 said, since a test reading any refusal sees one shape; (2) the `DPoP` challenge comes first and replaces the inner session's `Bearer` challenges, other challenges follow; (3) the inner session judges the token, so the login event is its own Bearer one and the binding check follows it (a key mismatch is refused after an accepted login event; BL-2823's `DpopEvent` carries the real reason); (4) decision 9's redaction is done for the HTTP server's three redactors (HTTP/1.x, HTTP/2, HTTP/3) by naming `DPoP` as a whole-value secret field.
- 2026-12-12 (BL-2822): Built decision 5 in `Surl.OpenIdProvider.UnitLibrary` (RFC 9449 sections 5, 6.1 and 8 re-read): the token endpoint takes an optional `OAuth2DpopBinding`, answers `token_type` `DPoP`, binds the access token (and a JWT's `cnf.jkt`) and a public client's refresh token to the proof key, refuses with `400` `invalid_dpop_proof` or `use_dpop_nonce` (one `DPoP-Nonce` from the `as` stream), and gives a Bearer token for a request with no proof. Decided by Claude under Stewart's delegation: (1) the error bodies keep the provider's fixed `error` and `error_description` pair like every other token endpoint error; (2) the proof's scheme is the listener's, its authority the request's `:authority` or `Host`; (3) a bound refresh token presented without a proof, or with a proof by another key, is `invalid_grant` and is not spent by the wrong key (RFC 9449 section 5 says the client MUST present a proof for the same key); (4) the resource side now takes a provider token bound to a key only with a proof by that key (`token-key-mismatch` otherwise) and `--dpop-bind` does not touch such a token, as decision 2 says; (5) the `oauth2` store's operation that decision 3 calls `mint_token` is `issue_token`, and it takes the optional `jkt` (43 base64url characters) and lists it. `DpopEvent` `TokenBound` is left to BL-2896, as the provider has no event stream.
