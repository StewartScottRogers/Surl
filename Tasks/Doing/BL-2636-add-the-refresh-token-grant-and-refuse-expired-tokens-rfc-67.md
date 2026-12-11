---
id: BL-2636
title: Add the refresh token grant and refuse expired tokens (RFC 6749 section 6, RFC 6750 section 3.1)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2633]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2636 — Add the refresh token grant and refuse expired tokens (RFC 6749 section 6, RFC 6750 section 3.1)

## Goal

Two parts:
- Code and device grants hand out a `refresh_token`, and `grant_type=refresh_token` exchanges it for a new access token, with rotation as ADR-0211 decides.
- An expired access token is refused with `401` and `WWW-Authenticate: Bearer error="invalid_token"`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24 ("refresh and expiry"). The recipe wants a test to see a token expire and be fetched again. ADR-0211 (BL-2623) decides rotation and lifetimes.

The expired-token challenge is the provider's to describe. Check whether BL-2626's HTTP hosting already writes `WWW-Authenticate` from the provider's answer. If it does not, record that in Notes and file a follow-up task for the HTTP server; do not widen this task.

Oracle: specification (ADR-0210): RFC 6749 sections 1.5 and 6, and RFC 6750 section 3 and 3.1 (`invalid_token`, with `error_description` optional). Expiry is judged on the injected clock.

## Acceptance criteria

- [ ] A refresh request with a live refresh token gets a new access token. A spent, revoked or unknown refresh token is `invalid_grant` (tests).
- [ ] The provider's check of an access token past `exp` on the injected clock yields the RFC 6750 section 3.1 `invalid_token` challenge (a test).
- [ ] Client credentials tokens get no refresh token, as RFC 6749 section 4.4.3 says (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: refresh tokens are rotated (the old one is spent, `invalid_grant` on reuse); lifetime `--oauth2-refresh-lifetime`, default 86400; `invalid_token` has no `error_description`.
- 2026-12-11: Backlog -> Doing.
