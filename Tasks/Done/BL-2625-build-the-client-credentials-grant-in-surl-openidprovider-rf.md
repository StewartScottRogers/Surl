---
id: BL-2625
title: Build the client credentials grant in Surl.OpenIdProvider (RFC 6749 section 4.4)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2623]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2625 — Build the client credentials grant in Surl.OpenIdProvider (RFC 6749 section 4.4)

## Goal

`Protocols/Http/Surl.OpenIdProvider.UnitLibrary` answers a token request with the client credentials grant: the client is authenticated by HTTP Basic or in the body, and the provider issues an opaque Bearer token with the lifetime it was given, or answers an RFC 6749 section 5.2 error.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16, the first slice of item 24. In the repro, today's `401` with no OAuth body makes the Curl port's client exit 8. ADR-0211 (BL-2623) is the design.

The library takes a parsed request (method, header fields, `application/x-www-form-urlencoded` body) and returns status, header fields and JSON body. It has no transport, and it gets its `TimeProvider` and its random source by injection. Its token book is the type BL-2628 later makes a store, so give it seed, reset, snapshot and restore methods now.

Oracle: specification (ADR-0210).
- RFC 6749 section 2.3.1: Basic with form-urlencoded id and secret, or `client_id` and `client_secret` in the body, never both.
- Section 4.4.2: `grant_type=client_credentials`, optional `scope`.
- Section 5.1: `access_token`, `token_type` `Bearer`, `expires_in`; `Cache-Control: no-store`.
- Section 5.2: `invalid_client` with `401` and `WWW-Authenticate` when Basic was used; `invalid_request`, `unsupported_grant_type`.

The unit-test bytes are written from those sections and the section 4.4.2 and 4.4.3 examples.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Protocols/Http/`, are listed in `Surl.slnx` in ordinal order, and have a `CLAUDE.md`. The library has its `ProtocolIsolationTests` row as ADR-0211's ADR-0002 amendment gives it.
- [x] A Basic-authenticated and a body-authenticated `client_credentials` request each get `200` with the section 5.1 members and `Cache-Control: no-store` (tests built on RFC 6749 4.4.2 and 4.4.3's example).
- [x] A wrong secret, an unknown client, a missing `grant_type`, an unsupported grant and both client authentication methods at once are each answered with the section 5.2 error and status (tests).
- [x] The token book says whether a token is live, and a token is expired once the injected clock passes its lifetime (a test with a manual `TimeProvider`).
- [x] Two books with the same random seed issue the same tokens (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

Built in Protocols/Http/Surl.OpenIdProvider.UnitLibrary: ClientCredentialsTokenEndpoint, OAuth2ClientBook, OAuth2TokenBook, IProviderRandom (cryptographic and seeded). The library does not yet reference Surl.Jose (BL-2624 has not landed); ProtocolIsolationTests already allows it in the row. Measured 100% line, 100% branch, worst CRAP 8, 76 tests.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: the book takes an `IProviderRandom` (cryptographic and seeded implementations; HMAC-SHA256 counter mode per kind), not `IIdentifierRandom`, which ADR-0124 decision 6 keeps free of secrets. The "same seed, same tokens" test uses the seeded one. Client secrets are kept as SHA-256 and compared in constant time; errors are fixed codes and fixed descriptions only (NFR-019).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Client credentials grant (RFC 6749 4.4) built in Surl.OpenIdProvider: Basic or body client auth, section 5.1 token and 5.2 errors, token book with TimeProvider and seeded random; 100% line and branch
