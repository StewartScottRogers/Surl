# Surl.OpenIdProvider.UnitLibrary

The OAuth 2.0 and OpenID Connect provider the HTTP server hosts (ADR-0211). It has no socket and no
clock of its own: it takes a parsed `HttpRequest` and answers an `HttpAnswer`, and gets its
`TimeProvider` and its `IProviderRandom` by injection.

Built so far (BL-2625), the client credentials grant of RFC 6749 section 4.4:

- `ClientCredentialsTokenEndpoint` - answers a token request: the client is authenticated by HTTP Basic
  or by `client_id` and `client_secret` in the body, never both (section 2.3.1), and gets an opaque
  Bearer token (section 5.1) or a section 5.2 error. Error bodies hold a fixed code and a fixed
  description only (`OAuth2ErrorText`; NFR-019).
- `OAuth2ClientBook` - the clients: ids and the SHA-256 of each secret, compared in constant time.
- `OAuth2TokenBook` - the tokens: only the SHA-256 of a value is kept; `Check` says whether a token is
  `Live`, `Expired`, `Revoked` or `Unknown` on the injected clock; `Seed`, `Reset`, `Snapshot` and
  `Restore` are what BL-2628's `oauth2` store will call. A snapshot holds what remains of each lifetime.
- `IProviderRandom` with `CryptographicProviderRandom` and `SeededProviderRandom` (HMAC-SHA256 in counter
  mode, one stream per `ProviderRandomKind`). It is not `IIdentifierRandom`, which ADR-0124 decision 6
  keeps free of secrets.

Namespace `Surl.OpenIdProvider`. References `Surl.Protocol.Abstractions`, `Surl.HttpMessage` and
`Surl.HttpServing` (ADR-0002's table); `Surl.Jose` joins when signed tokens are built. Never a protocol
server. Unit-test bytes are written from RFC 6749, never from the Curl port (ADR-0003, ADR-0210).
BL-2626 adds `OpenIdProvider` - what the HTTP server hosts: `Claims(path)`, `AnswerAsync` (the token endpoint), `TryAcceptToken` and `IsExpiredOrRevoked` for Bearer logins - with `OAuth2Principal` and `OAuth2TokenBook.Lookup`.
BL-2632 adds the discovery document (OpenID Connect Discovery 1.0 section 3, RFC 8414) at \/.well-known/openid-configuration\ and \/.well-known/oauth-authorization-server\, and the JWK Set of the public signing key at \/oauth2/jwks\ (\OpenIdDocumentEndpoint\; both \pplication/json\, \Cache-Control: no-store\). The signing key is EC P-256 (ES256), its scalar drawn from \IProviderRandom\ (\ProviderRandomKind.SigningKey\), its \kid\ the RFC 7638 thumbprint. The issuer is the one given, else the first request's listener origin (\ListenerOrigin.Of\), never \Host\. \Surl.Jose\ is now referenced.
BL-2633 adds the signed tokens (ADR-0211, decision 7): `OAuth2JwtIssuer` issues RFC 9068 JWT access tokens (`typ` `at+jwt`, `iss`, `exp`, `aud` the issuer, `sub`, `client_id`, `iat`, `jti` from `ProviderRandomKind.TokenId`, `scope` when granted) and OpenID Connect Core ID tokens (`OAuth2IdTokenRequest`: `iss`, `sub`, `aud` the client id, `exp`, `iat`, `auth_time`, `nonce` echoed, `at_hash`, the user's claims), both ES256 with the key the JWK Set publishes (`OAuth2SigningKey`, now private-key holding). `ClientCredentialsTokenEndpoint` takes an optional `OAuth2JwtIssuer`: with one it issues JWT access tokens and seeds each into the token book (so it is revocable), answering `503` when no issuer is known; without one it stays opaque. `OpenIdProvider.TryAcceptToken` also verifies a JWT-shaped token against the key, its `typ` and its `exp` on the injected clock. The `--oauth2-token-format` option and the user flows that call `IssueIdToken` come in later tasks. ES256 signatures are not repeatable, so tests compare claims.
BL-2628 adds to both books a `Changed` event (`OAuth2BookChange`: `Written` or `Deleted`, named `client/<id>` or `client/<id>/token/<token id>`, never a secret or a value), `OAuth2ClientBook.Remove`/`Ids`/`KeepAsStarted`/`Reset`/`Snapshot`/`Restore` and `OpenIdProvider.Clients`/`Tokens`, which the `oauth2` store uses.
