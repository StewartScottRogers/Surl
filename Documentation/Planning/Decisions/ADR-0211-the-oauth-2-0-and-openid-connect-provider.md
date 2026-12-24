# ADR-0211 — The OAuth 2.0 and OpenID Connect provider the HTTP server hosts

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2623, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 16 and
  24: the book's top "Protocols to Come" candidate and its first slice).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3, [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md)
  (decision 6: `IIdentifierRandom` never makes a secret), [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md)
  (what an exchange log withholds), [ADR-0189](ADR-0189-the-http-server-sets-cookies-from-set-cookie-options-and-publishes-the-cookies-curl-sends-back.md)
  and [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) (the decorator model), [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md)
  (`Seeds`).
- **Amends:** ADR-0002 decision 3's table (two rows; see decision 1).
- **Acted on by:** BL-2624 (`Surl.Jose`), BL-2625 (`Surl.OpenIdProvider`, client credentials), BL-2626 (HTTP hosting),
  BL-2627 (options), BL-2628 (the `oauth2` store), BL-2629 (`Surl.Api` and `surl-mcp`), BL-2630 (`--aihelp`), BL-2631 (pinned
  upstream curl), then BL-2632 to BL-2640 (discovery, JWKS, signed tokens, code with PKCE, device, refresh, options, hosts,
  help, pins).
- **Oracle:** the specifications, kind A under ADR-0210: RFC 6749 sections 2.3.1, 3.2, 4.1, 4.4, 5.1, 5.2 and 6; RFC 6750
  section 3.1; RFC 7636; RFC 8628; RFC 8414 and OpenID Connect Discovery 1.0; OpenID Connect Core 1.0; RFC 9068; RFC 7515,
  7517, 7518, 7519 and 7638. Pinned upstream curl 8.21.0's `--help all` was read on 2026-12-11 on the reference build in
  `UpstreamCurlBuilds.json`: it has `--oauth2-bearer` and no client credentials, authorization, device or refresh option. It
  can still send every request with generic options (`-u app:s3cret -d grant_type=client_credentials`, `-d`, `-D -`,
  `--oauth2-bearer`), and those requests are measured with `Record-CurlExchange.ps1` in BL-2631 and BL-2640 before any byte
  is pinned. This ADR pins no byte `surl` sends beyond what the RFCs fix. The Curl port's `--oauth2-client-credentials` is
  named here as context only; it is not evidence and never a client of this provider (ADR-0210 decision 2).

## Context

The book's `oauth2-get-a-token-and-call-an-api` recipe, with its C# and agent twins, gets its token from a Python
`token-server.py`. The book asks for a provider with discovery, a JWKS, signed ID and access tokens for fixed users, the
authorization code grant with PKCE, the device grant, refresh and expiry. Read from source on 2026-12-11:

- `surl --user :<token>` makes an account with the empty name; its password is a Bearer token, kept as a SHA-256 only
  (`AccountBook.CheckBearerToken`, ADR-0132 amendment 3). A request's login is judged by `IHttpAuthenticationSession` and
  published as a `LoginJudgedEvent`; `refuse-login` applies at `FaultStage.Login`.
- The HTTP server decorates `IHttpRequestHandler` (`Surl.HttpServing`) for cookies (ADR-0189) and added fields (ADR-0209),
  once for HTTP/1.x and HTTP/2 and once in `Http3ApplicationProtocol`, so a feature added there reaches all three versions.
- `IIdentifierRandom` may never make a secret (ADR-0124 decision 6), and `--random-seed` seeds only that source. A token is a
  secret. The book's tests nevertheless want repeatable tokens, so repeatability has to be its own opt-in.
- The BCL has `RSA` and `ECDsa` and `System.Text.Json`. It has no JOSE, and no way to make an RSA or EC key from a seed.

## Decision

### 1. Placement (kind A, with two horizontal libraries)

- `Cryptography/Surl.Jose.UnitLibrary` and `Surl.Jose.UnitTests` (BL-2624): base64url, JWS compact serialization signed and
  verified (RS256, PS256, ES256 in IEEE P1363 form), JWK for RSA and EC P-256, JWT claims, RFC 7638 thumbprints. It
  references nothing. ADR-0210 decision 3 named the library with the words "beside `Surl.Authentication`" and no folder; a
  hand-built primitive goes in `Cryptography/` (root `CLAUDE.md`, "Repository layout"), and that is where it is. It also holds
  `P256PublicPoint`: the public point of a private scalar, by double-and-add over `BigInteger`, because `ECParameters` needs
  `Q` and the BCL cannot make a key from a seed. Decision 8 uses it; the arithmetic is public-key arithmetic on a test key,
  not constant time, and the library says so.
- `Protocols/Http/Surl.OpenIdProvider.UnitLibrary` and `.UnitTests` (BL-2625 onward): the grants, the token book, the
  discovery and JWKS documents, the authorization and device endpoints. It has no socket. It references
  `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.HttpMessage.UnitLibrary`, `Surl.HttpServing.UnitLibrary` (for
  `HttpRequest` and `HttpAnswer`) and `Surl.Jose.UnitLibrary`, and never a protocol server. The ADR-0002 table gains both
  rows and `Surl.Protocol.Http.UnitLibrary`'s reference (ADR-0002's new amendment line); `ProtocolIsolationTests` follows.
- `Surl.Composition` composes one provider for an instance and hands the same object to the HTTP/1.x and HTTP/2 server and
  to HTTP/3, as it does one cookie list. `Surl.Composition.Stores` holds the `oauth2` store (decision 6). The HTTP server
  is the only server that hosts it. The extended MCP server's own authorization grants (`McpAuthorizationGrants`) are not
  touched and do not use it.
- `SURL_EXTENSIONS=0` does not turn it off (ADR-0210 decision 4: kind A); leaving its options unset does.

### 2. How the HTTP server hands the provider its paths, and accepts its tokens

- **Claiming paths.** `OpenIdProvider` exposes `bool Claims(string path)` and `Task<HttpAnswer> AnswerAsync(HttpRequest, ...)`.
  The HTTP server wraps its answerer in an `OpenIdProviderHandler` decorator, outermost after the fault stage and before the
  login judgement and the content store, in the one place HTTP/1.x, HTTP/2 and HTTP/3 share (the way `CookieHandler` is
  applied). A request whose path (query ignored) the provider claims is answered by it; every other request is handed on
  unchanged. With no provider the decorator is not added and every answer is byte for byte as before.
- **Claimed paths** are exactly these, by opt-in level: the token path (decision 3), always; and, once any OpenID Connect
  option of decision 4 is given, `/.well-known/openid-configuration`, `/.well-known/oauth-authorization-server`,
  `/oauth2/jwks`, `/oauth2/authorize` and `/oauth2/device`, which are fixed (the `.well-known` ones by RFC 8414 and OpenID
  Connect Discovery, the rest by this ADR so a test can hard-code them). A provider path shadows a served file and a route of
  the same path. A token path equal to one of the others is refused at start.
- **Login order.** The provider's endpoints are not behind the server's `-u`, `-U` or `--user` login: the token endpoint
  authenticates its own client (RFC 6749 section 2.3.1), discovery and the JWKS are public by definition, and `/oauth2/authorize`
  judges a user through the same `IAuthenticationPolicy` the HTTP server uses, so the `--user` accounts, their group rules
  and `refuse-login` apply to it. A fault rule on a provider path (`delay`, `drop`, `error` with `path=`) applies first, as on
  every HTTP path (ADR-0124 decision 4); no new fault kind is added.
- **Bearer login.** A request that carries `Authorization: Bearer <token>` and needs a login is judged first by the
  provider's `bool TryAcceptToken(ReadOnlySpan<byte> token, out OAuth2Principal principal)` when a provider exists, and, when
  it says no, by the existing policy exactly as today, so `--user :<token>` keeps working beside it and a request with no
  provider is unchanged. An accepted token is a login: the server publishes one `LoginJudgedEvent` (scheme `http` or `https`,
  `Account` the principal's name, `Mechanism` `bearer-oauth2`, never the token), and `refuse-login` still applies to it. The
  principal is the client id for a client credentials token and the account name for a user flow's token. A token is live
  while the book holds it unrevoked and unexpired on the injected `TimeProvider`; an opaque token is found by the SHA-256 of
  its value, and a JWT access token (decision 7) must also verify against the provider's key. A token the book knows is
  expired or revoked yields, on a request that needs a login, `401` with `WWW-Authenticate: Bearer error="invalid_token"` (RFC
  6750 section 3.1, no `error_description`); a token the book has never seen is refused as a bad Bearer token is refused today.
  Scope is recorded and published but not enforced on a served path.
- **The exchange log.** Request and response bodies of the claimed endpoints, and the `Authorization` field there, are
  withheld from the exchange log and traces as ADR-0182 withholds passwords and tokens: `client_secret`, `code`,
  `code_verifier`, `refresh_token`, `device_code`, `access_token`, `id_token`. BL-2626 adds the paths to the redaction and
  states it as an ADR-0182 amendment in its own diff.

### 3. The first slice: the client credentials token endpoint (RFC 6749 sections 2.3.1, 4.4, 5)

Options, each opt-in, none changing a default run:

| Option | Grammar | Default | Refusals (exit 2, `FailedInit`, the secret never echoed) |
| --- | --- | --- | --- |
| `--oauth2-client <id>:<secret>` | repeatable, at most 64; split at the first `:`; id 1 to 128 characters of `%x20-7E` without `:` (RFC 6749 appendix A, and a Basic user id has no `:`), secret 1 to 256 characters of `%x20-7E`; ids compared ordinally | none; giving one is what turns the provider on | no `:`, empty id or secret, a character outside the range, a duplicate id, a 65th |
| `--oauth2-token-path <path>` | begins `/`, 2 to 256 characters of `%x21-7E` without `?` and `#`, no `..` segment | `/oauth2/token` | otherwise, and equal to another claimed path |
| `--oauth2-token-lifetime <seconds>` | integer 1 to 31536000 | `3600` | outside the range, not a number |

- Any other `--oauth2-*` option (decision 4) without an `--oauth2-client` or `--oauth2-public-client` is refused as
  "needs a client" (exit 2).
- The server's listener must be secure: a provider on a plain `http` listener is refused at start (exit 2) unless
  `--oauth2-allow-http` is given. That option is a **loosening**: a peer on the network can read every secret and token, and
  a warning says so on standard error at start (RFC 6749 section 3.2 requires TLS; secure by default). `Surl.Api`'s
  `SurlServerOptions.OAuth2AllowPlainHttp` and `start_server`'s `arguments` are the same loosening and warn the same way.
- **The grant.** A `POST` to the token path with `Content-Type: application/x-www-form-urlencoded` (anything else, or any
  other method, is `invalid_request` as section 3.2 says) and `grant_type=client_credentials`. The client authenticates by
  HTTP Basic (user id and password form-encoded first, as section 2.3.1 says) or by `client_id` and `client_secret` in the
  body, never both (`invalid_request`). Secrets are compared in constant time against the stored SHA-256.
- **The answer** is `200`, `Content-Type: application/json;charset=UTF-8`, `Cache-Control: no-store`, `Pragma: no-cache`,
  `{"access_token":"...","token_type":"Bearer","expires_in":<n>}` plus `scope` when the request named one. Client credentials
  tokens get no refresh token (section 4.4.3). A token value is 32 random bytes in base64url (43 characters).
- **Scope** is any string of up to 16 space-separated scope tokens of `%x21 / %x23-5B / %x5D-7E`; it is granted as asked and
  recorded, never checked against a registry (a stand-in does not guess a test's scopes).
- **Errors** are RFC 6749 section 5.2: `invalid_request`, `invalid_client`, `invalid_grant`, `unauthorized_client`,
  `unsupported_grant_type`, `invalid_scope`, status `400`; `invalid_client` is `401` with `WWW-Authenticate: Basic realm="oauth2"`
  when the client tried Basic, else `400`. The body is `{"error":"<code>","error_description":"<text>"}` with the same
  headers as a success. **What may leave the server under NFR-019 (ADR-0006 section 3):** the fixed `error` code, and a fixed
  `error_description` constant per code, nothing else; never a client id, redirect URI, secret, verifier, token, path,
  exception text or version, and never `error_uri`. A malformed request is answered, never dropped, and the same for an unknown
  client and a wrong secret (`invalid_client` both, so the answer does not say which).
- **Time.** `expires_in` and every expiry come from the injected `TimeProvider` (UTC, whole seconds).

### 4. The OpenID Connect options (BL-2632 to BL-2640)

All opt-in; each is refused without a client (decision 3), `FailedInit` unless a row says otherwise. Giving any of them claims
the five extra paths of decision 2.

| Option | Grammar | Default | Notes |
| --- | --- | --- | --- |
| `--oauth2-public-client <id>` | repeatable (counts toward 64); id as above | none | a client with no secret, for code with PKCE and the device grant; it may not use client credentials (`unauthorized_client`) |
| `--oauth2-redirect-uri <id>=<uri>` | repeatable, at most 16 per client; `<uri>` absolute, `https`, or `http` to a loopback address (RFC 8252 section 7.3), no fragment, at most 512 characters, compared exactly (RFC 6749 section 3.1.2.3) | none: a client with no URI cannot use the code grant | an unknown client id, a relative URI, a fragment or a wildcard is refused |
| `--oauth2-user <account>[;<claim>=<value>]...` | repeatable, at most 64; `<account>` must be an account of the account book (`--user`, `-K`, or a seeded account) at start | none: with none, the authorize endpoint refuses every login | claims: `name`, `given_name`, `family_name`, `preferred_username`, `email`, `email_verified` (`true` or `false`), `locale` (OpenID Connect Core section 5.1), values at most 256 characters; `sub` is always the account name and cannot be set; an unknown account or claim is refused |
| `--oauth2-signing-key <file>` | a PEM file: `PRIVATE KEY` (PKCS#8), `RSA PRIVATE KEY` or `EC PRIVATE KEY`; RSA of 2048 bits or more, or EC P-256 | a key made at start (decision 8) | an unreadable file is `CouldNotReadFile` (37), and a file that is not such a key, a weaker key or another curve is `CertificateProblem` (58), each naming the file, never the key; a path-holding option, so `CommandLinePathMembers` classifies it |
| `--oauth2-issuer <url>` | an `https` URL (or `http` with `--oauth2-allow-http`), no query or fragment, at most 256 characters | the origin of the listener the request arrived on (the local endpoint, never the `Host` field, which a peer chooses), fixed at the first request | a wildcard listener address with no issuer is refused at start |
| `--oauth2-token-format <opaque\|jwt>` | | `opaque` | `jwt` issues RFC 9068 access tokens signed with the key; ID tokens are always JWTs |
| `--oauth2-refresh-lifetime <seconds>` | 1 to 31536000 | `86400` | |
| `--oauth2-allow-plain-pkce` | flag | off | a **loosening**: accepts `code_challenge_method=plain`; warns at start. RFC 7636 section 4.2 allows `plain` only for clients that cannot do S256; the default is S256 only |
| `--oauth2-seed <n>` | integer | none | decision 8; a **loosening**, warns at start |

Fixed, not options (a test reads them from discovery): the authorization code lives 60 seconds and is single use; the device
code lives 600 seconds with `interval` 5; the ID token has the access token's lifetime. These constants are the provider's
defaults, and a later option may be added to change one; none is repurposed.

### 5. The endpoints, in the order they are built

- **Discovery and JWKS (BL-2632).** `GET /.well-known/openid-configuration` and `GET /.well-known/oauth-authorization-server`
  answer one JSON document (OpenID Connect Discovery section 3, RFC 8414 section 2) with `issuer`, `authorization_endpoint`,
  `token_endpoint`, `jwks_uri`, `device_authorization_endpoint`, `response_types_supported` (`code`), `grant_types_supported`,
  `subject_types_supported` (`public`), `id_token_signing_alg_values_supported` (the key's algorithm),
  `token_endpoint_auth_methods_supported` (`client_secret_basic`, `client_secret_post`, `none`),
  `code_challenge_methods_supported` (`S256`, plus `plain` when allowed), `scopes_supported`. `GET /oauth2/jwks` answers a JWK
  Set of the public key only (`kty`, `use` `sig`, `alg`, `kid` the RFC 7638 thumbprint, and `n`/`e` or `crv`/`x`/`y`). Both
  are `application/json` with `Cache-Control: no-store`: a test that rotates a key between runs must not meet a stale copy.
- **Signed tokens (BL-2633).** The ID token carries `iss`, `sub`, `aud` (the client id), `exp`, `iat`, `auth_time`, `nonce`
  when the request had one, `at_hash`, and the user's claims for the requested scopes; the JWT access token carries RFC 9068
  section 2.2's `iss`, `sub`, `aud`, `exp`, `iat`, `jti` and `client_id`, `typ` `at+jwt`. Each is JWS compact, `alg` the key's
  (ES256 for a made key, RS256 for an RSA file), `kid` the thumbprint.
- **Authorization code with PKCE (BL-2634).** `GET /oauth2/authorize` with `response_type=code`, `client_id`, `redirect_uri`,
  `code_challenge`, `code_challenge_method=S256`, `scope`, `state`, `nonce`. The user is authenticated with HTTP Basic against
  the account book and must be an `--oauth2-user`; there is no web page. With no credentials the answer is `401` with
  `WWW-Authenticate: Basic realm="oauth2"`; a wrong password or a user outside the list is a `302` to the redirect URI with
  `error=access_denied` (and `state`). An unknown client or an unregistered `redirect_uri` is a `400` with no redirect (RFC
  6749 section 4.1.2.1). A missing `code_challenge` is `invalid_request` by redirect: **PKCE is required for every client**.
  Success is `302` with `code` and `state`. The code exchange is `grant_type=authorization_code` with `code`, `redirect_uri`
  and `code_verifier` (RFC 7636 section 4.6); a wrong verifier, a reused code, an expired one, another client's or another
  redirect URI is `invalid_grant`, and a reused code revokes the tokens it made (RFC 6749 section 4.1.2). `scope` containing
  `openid` adds an `id_token`.
- **Device (BL-2635).** `POST /oauth2/device` with `client_id` (and `scope`) answers `device_code`, `user_code`,
  `verification_uri` (`<issuer>/oauth2/device`), `expires_in`, `interval`, from the RFC 8628 section 6.1 alphabet
  (`BCDFGHJKLMNPQRSTVWXZ`, eight characters, shown `WDJB-MJHT`). `GET` of the verification URI answers a fixed `text/plain`
  note, no form. Polling is `grant_type=urn:ietf:params:oauth:grant-type:device_code`: `authorization_pending`, `slow_down`
  (the interval grows by 5 seconds, section 3.5), `access_denied`, `expired_token`, then tokens. **The approval is a store
  operation (decision 6), not an HTTP form**: a browserless test approves with `approve_device`. This is the whole approval
  mechanism for now; an HTTP approval form is not built, and a task is filed if a test needs one.
- **Refresh and expiry (BL-2636).** Code and device tokens carry a `refresh_token`. `grant_type=refresh_token` exchanges it for
  a new access token and **rotates** it: the old refresh token is spent, and presenting a spent, revoked, expired or unknown
  one is `invalid_grant`. The refresh token is opaque and has `--oauth2-refresh-lifetime`. An access token past its expiry on
  the injected clock is refused as decision 2 says.

### 6. Stand-in contract (ADR-0210 decision 6)

1. **Store.** A new `oauth2` store on `Surl.Composition.Stores`, held only by an instance with a provider, in
   `OAuth2StoreRegistration` and `OAuth2StoreOperationsTests` (BL-2628). It holds clients (id, a SHA-256 of the secret,
   public or not, redirect URIs), tokens (an id, kind, client, subject, scope, issued, expires, revoked, and a SHA-256 of the
   value, never the value), codes and device codes (hashed, with their client, challenge, nonce, state and expiry), so a
   snapshot holds no usable secret. The provider reads and writes through that book only. Cross-protocol: a token it issues
   is accepted by the HTTP server's login, and a test that seeds `--user alice:pw` with `--oauth2-user alice` gets the same
   account on SFTP, IMAP and HTTP Basic.
   Operations, each a store operation reachable through every host's generic `list_store_operations` and
   `run_store_operation` (no new host code): `add_client`, `remove_client`, `list_clients` (never a secret), `issue_token`
   (a client, a subject, a scope and optionally a value, so a test can seed a known token), `revoke_token` (by id),
   `list_tokens`, `list_codes`, `list_device_codes`, `approve_device` (`user_code`, `account`), `deny_device` (`user_code`).
2. **Events.** Every exchange is already one exchange event of the HTTP server. Each store change publishes a
   `StoreChangedEvent` for store `oauth2`: `Written` for a client, token, code or device-state change, `Deleted` for a removal
   or revoke, `Seeded`, `Reset` and `Restored`, with a name that is a client id, a token id or a user code, **never a token,
   code, device code, secret or verifier**. A Bearer login is a `LoginJudgedEvent` (decision 2). No new `SurlEvent` kind and no
   new `StoreChange` member is added (ADR-0171 is not triggered); the name carries the kind (`client/app`, `token/<id>`,
   `device/<user code>`).
3. **Seed, reset, snapshot.** Seed through `--seed oauth2:<operation>;...` (ADR-0201's `Seeds`; `surl-mcp` and `Surl.Api` reach
   the same operations), or the control endpoint. `Reset` drops every token, code, device code and runtime client and keeps the
   clients given by the options. Snapshot and restore carry clients and tokens with what remains of each token's lifetime
   (not an absolute time, so a restore in a later run is still alive).
4. **Faults.** `refuse-login` applies at the token endpoint's client authentication (`401 invalid_client`, a `LoginJudgedEvent`
   with `IsRefusedByFault`), at the authorize endpoint's user login, and at a Bearer login. `delay`, `drop` and `error` apply
   to every provider path through `path=`, as to any HTTP path, so `--fault 'error;path=/oauth2/token;status=503'` makes the
   endpoint fail and a test sees its client's retry. `out-of-space` does not apply (the book is memory-only).
5. **Time and randomness.** Every lifetime, expiry, `iat`, `exp` and device interval comes from the injected
   `TimeProvider`; nothing reads `DateTime.UtcNow`. Secrets (tokens, codes, device codes, the made key) come from
   `RandomNumberGenerator` by default. Repeatability is decision 8's opt-in.

### 7. The three hosts and `--aihelp`

- `surl`: the options above, each with its `OptionArgumentType`, categories `auth`, `security` and `testing` where the rule
  fits, and `-K` file lines of the same names. The warnings (decisions 3, 4 and 8) are written once at start. BL-2627 adds
  the first slice's options, BL-2637 the rest.
- `Surl.Api`: `SurlServerOptions` members `OAuth2Clients` (a list of id and secret pairs), `OAuth2PublicClients`,
  `OAuth2TokenPath`, `OAuth2TokenLifetime`, `OAuth2AllowPlainHttp` (BL-2629) and `OAuth2RedirectUris`, `OAuth2Users`,
  `OAuth2SigningKey` (a PEM string, so an in-memory test needs no file), `OAuth2Issuer`, `OAuth2TokenFormat`,
  `OAuth2RefreshLifetime`, `OAuth2AllowPlainPkce` and `OAuth2Seed` (BL-2638). Added, never repurposed; a null or misused
  value is an `ArgumentException`.
- `surl-mcp`: `start_server` takes the same through `arguments` (the option names), so no new tool; `oauth2` is a store, so
  `list_store_operations` and `run_store_operation` reach `approve_device` and the rest.
- `--aihelp`: the topic `auth` gains the provider (BL-2630, BL-2639) and `testing` how a test approves a device code and
  resets the store. No new protocol topic: the provider is not a scheme. An example serves a token endpoint and shows the two
  curl lines (`curl -u app:s3cret -d grant_type=client_credentials`, then `curl --oauth2-bearer`). At the command line a
  device code is approved through the control endpoint, because `--seed` runs before any code exists.
- No new `SurlExitCode` member: the refusals use `FailedInit`, `CouldNotReadFile` and `CertificateProblem`.

### 8. Determinism and keys

- `--oauth2-seed <n>` (`SurlServerOptions.OAuth2Seed`) makes every token, code, device code, user code and the made signing key
  repeatable. It is **not** `--random-seed`: that one feeds `IIdentifierRandom`, which ADR-0124 decision 6 keeps free of
  secrets, and widening it would make every non-secret source predictable too. The provider takes an `IProviderRandom`
  (its own interface: `NextBytes`), with a cryptographic implementation and a seeded one (HMAC-SHA256 in counter mode over the
  seed and a label, one stream per kind, so adding a code does not shift a token). A seeded provider makes its tokens
  guessable, so the option is a loosening and writes `warning: --oauth2-seed makes every OAuth 2.0 token and key predictable`
  on standard error (the secret-free wording is a constant).
- The made signing key is an EC P-256 key. Without a seed it is `ECDsa.Create`. With a seed the private scalar is derived
  from the seeded stream (reduced into `1..n-1`) and `Surl.Jose.P256PublicPoint` supplies `Q`, so the same seed gives the
  same JWKS and `kid`. An ECDSA signature is randomised by the BCL, so the same seed gives the same claims and the same
  verifying key but not the same signature bytes; a test compares claims, never a token string. An RSA key is read from a
  file (`--oauth2-signing-key`) and never made. RS256 and PS256 signatures are deterministic or salted by the BCL as the
  algorithm says.

### 9. What this means for the chain

BL-2624 to BL-2640 are as filed, with these changes, each logged in its task:

- BL-2624 adds `P256PublicPoint` (decision 1 and 8).
- BL-2625 takes an `IProviderRandom` and a client book, not `IIdentifierRandom`; the "same seed, same tokens" test is with
  the seeded `IProviderRandom`.
- BL-2626 adds the redaction of the claimed paths (decision 2) and the `invalid_token` challenge's place; the order of the
  decorator is decision 2's.
- BL-2627 adds `--oauth2-allow-http` and `--oauth2-seed`'s wiring place (the option itself is BL-2637's); a plain `http`
  listener is refused at start, and that warning is its warning criterion.
- BL-2628 names the operations of decision 6 and the store-change names.
- BL-2629 and BL-2638 name the `SurlServerOptions` members of decision 7.
- BL-2634's `plain` PKCE is refused unless `--oauth2-allow-plain-pkce`; BL-2635's approval is the store operation only;
  BL-2636 rotates refresh tokens.
- BL-2637 owns every option of decision 4 and decision 8.
- BL-2639's device example uses the control endpoint, not `--seed`.
- BL-2631 and BL-2640 are upstream curl with generic options only; neither names the Curl port.

## Consequences

Good:
- One new horizontal library and one primitive library, and the HTTP server gains one decorator it already has a model for;
  no protocol server references another.
- Every state change a test needs (add a client, mint or revoke a token, approve a device) is a store operation every host
  already reaches, observed on the one event stream, and seeded, reset and snapshotted like the other stores.
- A token never appears in an event, a snapshot, an error body or the log.
- A test can repeat a whole run, tokens and keys included, with one option, and the option says it is unsafe.

Costs and caveats:
- A provider on plain `http` needs `--oauth2-allow-http` and a warning; the Surly book's twins that start on `http` set it.
- The issuer is the listener's address, so a test that starts on port 0 sees it only after the bind, and an HTTP/3-only server
  needs `--oauth2-issuer`. A run through a proxy sets it too.
- No browser page, no consent screen, no `userinfo`, no dynamic client registration, no token introspection or revocation
  endpoint, no `client_secret_jwt` or `private_key_jwt`, no `implicit` or `password` grant (RFC 9700 removes the last two).
  The store's `revoke_token` stands in for a revocation endpoint. Each can be added as an option; none is a promise.
- Scope is not enforced on a served path.

## Alternatives considered

- **Seed tokens from `--random-seed`.** Rejected: ADR-0124 decision 6 keeps secrets out of `IIdentifierRandom`, and
  changing what `--random-seed` means would break every run that already uses it.
- **Put the provider in `Surl.Protocol.Http.UnitLibrary`.** Rejected: it has its own state machine, book and formats,
  and ADR-0210 decision 3 says a piece with its
  own state machine or format goes beside the server.
- **Put the provider in an extended server on its own scheme.** Rejected: the token endpoint is an `https` path
  (ADR-0210 kind A), and an extended server never changes how an original scheme is served.
- **Approve a device code through an HTTP form.** Deferred, not refused: a store operation is deterministic for a test and
  needs no second client; the form can be added with `--oauth2-user` accounts if a test needs it.
- **Accept the token only as the empty-name `--user` account.** Rejected: the server must know the token's subject, client
  and expiry, and a token minted after start cannot be an account the book was given at start.
- **Make the provider the HTTP server's login policy.** Rejected: the policy is account based and the book knows no
  principal beyond a name; the provider is asked first and the policy keeps its own meaning.
- **Hand-write RSA key generation to make an RSA key from a seed.** Rejected: an EC P-256 key is enough for the book, and an
  RSA key a test needs is given as a file.

**Amendment 2026-12-11 (BL-2628, decided by Claude under Stewart's delegation).** The store change for a token is named client/<client id>/token/<token id> (and a client client/<id>), so an event names the client as well as the token; changes are Written or Deleted from the books' own events, so a seed through an operation is Written too. The operations list_codes, list_device_codes, pprove_device and deny_device join with the books they need (BL-2634, BL-2635).

**Amendment 2026-12-24 (BL-2990, decided by Claude under Stewart's delegation).** Discovery says what the endpoints accept, in every configuration.
`grant_types_supported` is the token endpoint's own list of grants it does not answer `unsupported_grant_type`, so `refresh_token` is in it
exactly when refresh tokens are served. `response_types_supported` is `code` with an authorization endpoint and empty without one (the member is
required, and no response type is served). With an authorization endpoint the document also says `response_modes_supported` `query` and
`request_uri_parameter_supported` false, whose defaults claim more than the endpoint takes. `scopes_supported` (`openid`, `profile`, `email`;
listed in decision 5 but not written until now) is given with the code or device grant; any other scope is still accepted.
`dpop_signing_alg_values_supported` (RFC 9449 section 5.1) is given when the token endpoint judges DPoP proofs (`--dpop-required`).
