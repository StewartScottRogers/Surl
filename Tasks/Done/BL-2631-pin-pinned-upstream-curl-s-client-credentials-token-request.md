---
id: BL-2631
title: Pin pinned upstream curl's client credentials token request and Bearer call against surl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2627]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlGetsAnOAuth2TokenFromSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2631 — Pin pinned upstream curl's client credentials token request and Bearer call against surl

## Goal

An `Integration` test shows pinned upstream curl 8.21.0 getting a token from `surl --oauth2-client app:s3cret` with a hand-made client credentials request, and fetching a file with it through `--oauth2-bearer`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16.

Oracle: the provider's answers are judged by RFC 6749 (ADR-0210). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-u`, `-d` and `--oauth2-bearer`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port: this is an original `https` server (ADR-0083 decision 1).

Cases:
1. `curl -sS -u app:s3cret -d grant_type=client_credentials https://127.0.0.1:<port>/token --cacert server.pem`: `200`, a JSON body with `access_token`.
2. `curl -sS --oauth2-bearer <that token> https://.../hello.txt`: the file.
3. `-u app:wrong`: `401` with `invalid_client`; curl exits 0, and with `-f` exits 22.

## Acceptance criteria

- [x] `UpstreamCurlGetsAnOAuth2TokenFromSurlTests` holds the three cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] The recorded request bytes for cases 1 and 2 are committed as fixtures beside the test, and the test checks that `surl` read those bytes as RFC 6749 section 2.3.1 says.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: upstream curl only, with generic options; no Curl port client. Cases 1 and 2 are Basic and body client authentication.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Pinned: curl 8.21.0 exits 0 on all recordings; 8 Integration tests pass. Found and fixed: the provider's answers had no Content-Length, so curl waited for a close (exit 28 on a timeout).
- 2026-12-11: Doing -> Done. Pinned upstream curl's Basic and body client credentials requests and Bearer call against surl; provider answers now carry Content-Length
