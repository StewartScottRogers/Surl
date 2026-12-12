---
id: BL-2753
title: Pin pinned upstream curl's Privacy Pass challenge, token request and redemption against surl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2750]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlRedeemsAPrivateTokenAtSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2753 — Pin pinned upstream curl's Privacy Pass challenge, token request and redemption against surl

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 doing the whole exchange against `surl`'s issuer and origin, with the test doing the client's cryptography in C#:
1. curl gets the `401` challenge;
2. curl posts a `TokenRequest` built by the test (`--data-binary @file -H "Content-Type: application/private-token-request"`) and receives the `TokenResponse`;
3. curl redeems the finalized token with `-H "Authorization: PrivateToken token=..."` and is served `200`;
4. a second redemption is refused.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18.

Oracle: the server is judged by RFC 9577 and RFC 9578 (ADR-0210, ADR-0224). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `--data-binary` and `-H` but no `--privacy-pass`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlRedeemsAPrivateTokenAtSurlTests` holds the cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code, the status and the `WWW-Authenticate` value, and the token response finalizes to a valid token in the test.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Pinned curl 8.21.0 (win-x64 reference, SHA-256 0E773709...8778) has no Privacy Pass option, so the test builds the token with PrivacyPassTokenRequester and curl carries the bytes. Server started with AdditionalArguments (BL-2751 adds the typed members) and AllowAnonymous, since the issuer path asks the instance login (ADR-0224 decision 3). Cases: challenge, directory, token request (finalizes), 422 for a short body (exit 0, 22 with -f), redemption 200 then replay 401, replay with -f exits 22, token for another path 401.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): confirmed with no change to the criteria: the three requests are `curl -i`, `--data-binary @request.bin` with `Content-Type: application/private-token-request`, and `-H "Authorization: PrivateToken token=..."`; the key comes from `--privacy-pass-seed` so the test's signer matches the directory.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned curl 8.21.0 runs the Privacy Pass challenge, directory, token request and redemption (200, then 401 replay) against surl; 7 Integration tests
