---
id: BL-2787
title: Withhold the OpenID provider's claimed-path bodies from the exchange log (ADR-0182 amendment)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2626]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.HttpServing.UnitLibrary, Documentation/Planning/Decisions/ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2787 — Withhold the OpenID provider's claimed-path bodies from the exchange log (ADR-0182 amendment)

## Goal

The exchange log and traces of an HTTP server with an OpenID provider never hold the request or response body of a path the provider claims, over HTTP/1.x, HTTP/2 and HTTP/3.

## Context

ADR-0211 decision 2, last bullet, gave this to BL-2626: withhold the claimed endpoints' bodies (`client_secret`, `code`, `code_verifier`, `refresh_token`, `device_code`, `access_token`, `id_token`) as ADR-0182 withholds passwords and tokens, and state it as an ADR-0182 amendment. BL-2626 hosted the token endpoint and Bearer logins but left this out, because the byte-level redactors (`HttpConnectionBytesRedactor`, `Http2RequestBytesRedactor`, `Http3RequestBytesRedactor`) do not know the request path of a body they see. `Authorization` is already masked by them. `HttpProtocolServer.CreateRedactor` is where the provider's `Claims(path)` would reach them.

## Acceptance criteria

- [x] A token request's body (HTTP/1.1, HTTP/2, HTTP/3) is not in the exchange log's received-bytes notes, and the token response body is not in its sent notes (tests).
- [x] A request to an unclaimed path is logged as before (a test).
- [x] ADR-0182 gains an amendment stating the rule.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

Filed by the BL-2626 lane.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. The exchange log (-v, traces, --log-file, Api Log) holds no body of a request to a path the OpenID provider claims nor of its response over HTTP/1.1, HTTP/2 and HTTP/3 (ADR-0182 amendment 38); events stay raw per decision 4.
