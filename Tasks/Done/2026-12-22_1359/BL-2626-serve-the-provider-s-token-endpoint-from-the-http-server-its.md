---
id: BL-2626
title: Serve the provider's token endpoint from the HTTP server, its tokens taken as Bearer logins
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2625]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2626 — Serve the provider's token endpoint from the HTTP server, its tokens taken as Bearer logins

## Goal

When the HTTP server is given an `OpenIdProvider`, it does two things:
- answers every path the provider claims (the token endpoint for now) from the provider, over HTTP/1.1, HTTP/2 and HTTP/3;
- accepts a live token the provider issued as `Authorization: Bearer <token>`, as it accepts `--user :<token>` today.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16 (and item 24 later). ADR-0211 (BL-2623) decides two things: the paths the provider claims, and where its tokens are checked against the login policy.

Build the dispatch generically, so that BL-2632 to BL-2636 add endpoints by changing only `Surl.OpenIdProvider`. Follow ADR-0201 decision 4: a provider answer comes after a fault rule's chosen error and before the content store. An expired or unknown token is refused as any bad Bearer token is today.

Oracle: specification (ADR-0210). Pinned upstream curl 8.21.0 can drive both halves, with `-u app:s3cret -d grant_type=client_credentials` and `--oauth2-bearer`, and BL-2631 pins them.

Stand-in: a token the provider issues and a login made with it are both seen on the event stream. The login is a `login_judged` event, as for any Bearer login, so a test can wait for it.

## Acceptance criteria

- [x] A token request on HTTP/1.1, HTTP/2 and HTTP/3 is answered from the provider (tests).
- [x] `GET /hello.txt` with `Authorization: Bearer <issued token>` is served, and the login publishes a `LoginJudgedEvent` (a test).
- [x] The same request after the injected clock passes the token's lifetime is refused as a bad Bearer token is refused today (a test).
- [x] Without a provider, every answer is byte for byte as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: the decorator `OpenIdProviderHandler` sits after the fault stage and before the login judgement (decision 2), so claimed paths bypass `-u`. A live provider token is a login with `Mechanism` `bearer-oauth2`, account the principal name, never the token. Also: withhold the claimed paths' bodies and `Authorization` from the exchange log (ADR-0182 amendment in this diff), and answer `invalid_token` for a token the book knows is expired or revoked (BL-2636 tests it).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Token endpoint served over HTTP/1.1, HTTP/2, HTTP/3; live provider tokens accepted as Bearer logins (bearer-oauth2). Claimed-path log redaction deferred to BL-2786.
