---
id: BL-2623
title: Decide the OAuth 2.0 and OpenID Connect provider's design
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0211-the-oauth-2-0-and-openid-connect-provider.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2623 — Decide the OAuth 2.0 and OpenID Connect provider's design

## Goal

ADR-0211 designs the provider the HTTP server hosts. It is built in slices: the client credentials token endpoint first (report item 16), then discovery, a JWKS, signed ID and access tokens, the authorization code grant with PKCE, the device grant, refresh, and expiry (item 24).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 16 and 24.

Item 24 is the book's top "Protocols to Come" candidate (score 8.85), and item 16 is its first slice. Waiting on it: `oauth2-get-a-token-and-call-an-api` with its C# and agent twins, whose issuer today is the Python `token-server.py`.

Oracle: specification, under ADR-0210 (BL-2622). Pinned upstream curl 8.21.0's `--help all`, read 2026-12-11 on the reference build in `UpstreamCurlBuilds.json`, has `--oauth2-bearer` but no `--oauth2-client-credentials` and no flows; those are the Curl port's. The provider is judged by:
- RFC 6749 sections 2.3.1, 4.1, 4.4, 5.1, 5.2 and 6;
- RFC 6750 section 3.1;
- RFC 7636;
- RFC 8628;
- RFC 8414 and OpenID Connect Discovery 1.0;
- OpenID Connect Core 1.0;
- RFC 9068;
- RFC 7515, RFC 7517, RFC 7518 and RFC 7638.

Upstream curl can still drive the token endpoint (`-u app:s3cret -d grant_type=client_credentials`) and the API call (`--oauth2-bearer`), and those exchanges are measured (BL-2631, BL-2640).

The chain this ADR governs:
- BL-2624: `Surl.Jose`;
- BL-2625: `Surl.OpenIdProvider` with the client credentials grant;
- BL-2626: HTTP hosting;
- BL-2627: options;
- BL-2628: store;
- BL-2629 to BL-2631: hosts, help and pins;
- BL-2632 to BL-2640: the OpenID Connect slices.

## Acceptance criteria

- [x] `ADR-0211-the-oauth-2-0-and-openid-connect-provider.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides the following:
  - placement: `Protocols/Http/Surl.OpenIdProvider.UnitLibrary` and `Cryptography/Surl.Jose.UnitLibrary`, added to ADR-0002 decision 3's table by an amendment there;
  - how the HTTP server hands it the paths it claims;
  - how an issued token is accepted as a Bearer login, beside `--user :<token>`.
- [x] Options, decided with grammar, defaults and refusals:
  - `--oauth2-client <id>:<secret>`, repeatable;
  - the token path;
  - the token lifetime;
  - then the OpenID Connect options: signing key, redirect URIs, and which `--user` accounts are its users.
  Each is opt-in, and the ADR says which are loosenings that warn.
- [x] Stand-in:
  - the `oauth2` store holds clients, issued tokens, codes and device codes; it is seeded, reset, snapshotted and restored, and its changes are published as `StoreChangedEvent`s;
  - a test approves a device code through a store operation;
  - which faults apply (for example `refuse-login` at the token endpoint);
  - determinism: token values come from a seedable random source, and expiry from the injected `TimeProvider`.
- [x] Surfaces: `SurlServerOptions` members and `start_server`'s reach (`arguments`, or fields), the `--aihelp` topic or topics, and the error bodies (RFC 6749 section 5.2 JSON) that are allowed to leave the server under NFR-019.
- [x] `Documentation/Product/Requirements.md` gains the provider's functional requirement row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0211 decides the OAuth 2.0 and OpenID Connect provider: Surl.Jose and Surl.OpenIdProvider, options, oauth2 store, faults, determinism; chain BL-2624 to BL-2640 adjusted
