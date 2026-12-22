---
id: BL-2633
title: Issue signed JWT access tokens and ID tokens for fixed users (RFC 9068, OpenID Connect Core 1.0)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2632]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2633 — Issue signed JWT access tokens and ID tokens for fixed users (RFC 9068, OpenID Connect Core 1.0)

## Goal

The provider can issue access tokens as JWTs signed with its published key (RFC 9068), and ID tokens (OpenID Connect Core 1.0 section 2) for the fixed users ADR-0211 names. The HTTP server still accepts its own access tokens as Bearer logins.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24 ("signed ID and access tokens for fixed users"). ADR-0211 (BL-2623) says whether client credentials tokens become JWTs or stay opaque by choice. `Surl.Jose` (BL-2624) signs them.

Oracle: specification (ADR-0210).
- RFC 9068 section 2: `typ` `at+jwt`, with `iss`, `exp`, `aud`, `sub`, `client_id`, `iat` and `jti`.
- OpenID Connect Core 1.0 section 2: `iss`, `sub`, `aud`, `exp`, `iat`, `auth_time` when asked, and `nonce` when given.

Times come from the injected `TimeProvider`.

## Acceptance criteria

- [x] An issued access token is a JWS that `Surl.Jose` verifies with the JWKS key, and it has every RFC 9068 section 2.2 claim (tests).
- [x] An ID token for a fixed user has every OpenID Connect Core section 2 REQUIRED claim, with `aud` the client id and `nonce` echoed when the request carried one (tests).
- [x] The token book accepts a JWT it issued and refuses one signed by another key, or one whose `exp` has passed on the injected clock (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in `Surl.OpenIdProvider`: `OAuth2JwtIssuer` (access and ID tokens; the access token's `aud` is the issuer), `OAuth2IdTokenRequest`, a private-key-holding `OAuth2SigningKey`, and an optional JWT issuer on `ClientCredentialsTokenEndpoint` and `OpenIdProvider` (JWTs are seeded into the book and also verified on Bearer acceptance). The `--oauth2-token-format` option and the user flows that call `IssueIdToken` are later tasks.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: the made key is EC P-256 (ES256), an RSA key comes only from `--oauth2-signing-key`; ECDSA signature bytes are not repeatable, so tests compare claims. Token format is `--oauth2-token-format`, default `opaque`; ID tokens are always JWTs; a JWT access token must also be in the book to be live (revocable).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. OAuth2JwtIssuer issues RFC 9068 JWT access tokens and OpenID Connect ID tokens signed with the JWKS key; the token endpoint and Bearer acceptance honour JWTs; library at 100% coverage
