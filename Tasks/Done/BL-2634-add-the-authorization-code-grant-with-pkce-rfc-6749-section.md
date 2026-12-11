---
id: BL-2634
title: Add the authorization code grant with PKCE (RFC 6749 section 4.1, RFC 7636)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2633]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2634 — Add the authorization code grant with PKCE (RFC 6749 section 4.1, RFC 7636)

## Goal

The provider answers the authorization endpoint without a browser page, for the user ADR-0211 names, by redirecting to a registered `redirect_uri` with a code. It then exchanges that code at the token endpoint once, checking the PKCE `code_verifier` (S256, and plain only if ADR-0211 allows it).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24 ("the authorization code flow with PKCE"; item 16 names it for the twins). ADR-0211 (BL-2623) decides how a user is chosen with no login page. Examples are `login_hint`, a default user, or a `--user` login on the authorize request; take the one it decides.

Oracle: specification (ADR-0210).
- RFC 6749 sections 4.1.1 to 4.1.4, and the errors of 4.1.2.1 and 5.2.
- RFC 7636 sections 4.1 to 4.6: Appendix B's verifier `dBjftJeZ4CVP-mJ92K9JRDjeKV3G1Ldp3hRwXYXBQ3wT`, and S256 challenge `E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM`, are a test vector.
- OpenID Connect Core section 3.1, for `openid` scope and the ID token.

A code is single-use, short-lived on the injected clock, and bound to its client and `redirect_uri`.

## Acceptance criteria

- [x] The authorize request answers `302` with `code` and `state` in the `Location` query, and an unregistered `redirect_uri` is refused without a redirect, as section 4.1.2.1 requires (tests).
- [x] The code exchange with the RFC 7636 Appendix B verifier succeeds. A wrong verifier, a reused code and an expired code are `invalid_grant` (tests).
- [x] With `scope=openid`, the token answer holds an `id_token` (a test).
- [x] Each code issued and used is visible to the `oauth2` store's read operation. If that needs a change to `OAuth2StoreRegistration`, file it as a follow-up task, not here.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: PKCE is required for every client; `plain` is refused unless `--oauth2-allow-plain-pkce`; the user is authenticated with HTTP Basic through `IAuthenticationPolicy` and must be an `--oauth2-user`; a reused code revokes the tokens it made; code lifetime 60 s.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: RFC 7636 Appendix B's verifier in this task text was mistyped (44 characters); the real pair is dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk and E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM, tested. Codes are visible through OAuth2CodeBook.List() (id, client, subject, scope, state, never a value); BL-2628's OAuth2StoreRegistration does not read it yet, so the store needs a follow-up to expose list_codes and reset the code book.
- 2026-12-11: Doing -> Done. Authorization code grant with PKCE, authorize endpoint, code book and id_token built; library 100% line and branch
