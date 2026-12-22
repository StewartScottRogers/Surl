---
id: BL-2637
title: Add the options the OpenID Connect flows need: signing key, redirect URIs and users
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2634, BL-2635, BL-2636]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/OpenIdConnectOptionTests.cs, Application/Surl.Composition.UnitLibrary/OAuth2Composition.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2637 — Add the options the OpenID Connect flows need: signing key, redirect URIs and users

## Goal

`surl` takes the OpenID Connect options ADR-0211 names, for example:
- a signing key file;
- each client's redirect URIs;
- which accounts are the provider's users.

With them, the discovery, code, device and refresh flows run against a key and users the test chose.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24. ADR-0211 (BL-2623) fixes the names, grammar and refusals. BL-2632 to BL-2636 built the flows.

A key file is read at start through `SurlServerCompositionSeams.ReadStartFile`, as `--key` is. A path option must be classified in `Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs`, or `CommandLinePathMembersTests` fails and `surl-mcp`'s root confinement would miss it.

Oracle: specification (ADR-0210).

## Acceptance criteria

- [x] `OpenIdConnectOptionTests` covers each option's valid forms and refusals. An unreadable or wrong-type key file is the exit code ADR-0211 names, with a message naming the file.
- [x] With a key file given, the JWKS publishes that key's public half (a composition-level test).
- [x] Every path-holding option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the options and members.
- [x] A composition-level test gets a code from `/oauth2/authorize` under a `--oauth2-user` login and redeems it at the token endpoint (BL-2634's `IOAuth2UserDirectory` gets its production implementation here).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

- OpenID Connect mode (code grant, ID tokens, refresh tokens, discovery) turns on when any option of decision 4 other than the first slice's is given; with only `--oauth2-client` options the provider is the client credentials endpoint as before.
- Decided by Claude under Stewart's delegation: `--oauth2-user` is checked against the accounts known before the lock (`--user`, `--user-file`, mailboxes), so an account made later by `--seed` is not seen; ADR-0211's refusal of a wildcard listener with no issuer is not built, because the issuer is the listener's local endpoint, never a wildcard.
- The refresh-token store reset and change events are done here; snapshot, restore and revoke of refresh tokens are filed as BL-2843.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: owns every option of ADR-0211 decision 4 and `--oauth2-seed` (decision 8): `--oauth2-public-client`, `--oauth2-redirect-uri`, `--oauth2-user`, `--oauth2-signing-key` (unreadable file `CouldNotReadFile` 37, wrong type or weak key `CertificateProblem` 58), `--oauth2-issuer`, `--oauth2-token-format`, `--oauth2-refresh-lifetime`, `--oauth2-allow-plain-pkce`, `--oauth2-seed`. Loosenings that warn: `--oauth2-allow-plain-pkce`, `--oauth2-seed`. Criteria added: the warnings are written at start (tests); `--oauth2-user` refuses an unknown account or claim.
- 2026-12-11: BL-2634 (f2fedb6e3) built the authorize endpoint over a new `IOAuth2UserDirectory` with no production implementation. Composition must supply one over the account book and `--oauth2-user`, wire `OAuth2AuthorizationEndpoint` and the `OAuth2CodeBook` into the composed provider, and pass `--oauth2-allow-plain-pkce` as its `allowPlainChallenge`. Criterion added: a composition-level test gets a code from `/oauth2/authorize` with a `--oauth2-user` login and redeems it at the token endpoint.

- 2026-12-11: task-planner: touches gains `Application/Surl.Composition.UnitLibrary/OAuth2Composition.cs`, where BL-2627 composes the provider and where the authorize endpoint is wired. Composing the device endpoint (`device:` and `devices:`) is BL-2830, which waits for this task.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. OpenID Connect options added: signing key, public clients, redirect URIs, users, issuer, token format, refresh lifetime, plain PKCE, seed; 100% line and branch measured
