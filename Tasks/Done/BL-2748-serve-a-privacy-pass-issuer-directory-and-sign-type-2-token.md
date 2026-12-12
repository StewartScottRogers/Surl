---
id: BL-2748
title: Serve a Privacy Pass issuer directory and sign type 2 token requests on the HTTP server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2747]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2748 — Serve a Privacy Pass issuer directory and sign type 2 token requests on the HTTP server

## Goal

With ADR-0224's issuer opt-in, the HTTP server does the following:
- serves `GET /.well-known/private-token-issuer-directory` (`application/private-token-issuer-directory`);
- answers a `POST` of `application/private-token-request` to the issuer request path with a `TokenResponse` (`application/private-token-response`) signed by the issuer key.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. ADR-0224 (BL-2745) is the design, and BL-2747 built the encodings. The issuer key arrives as constructor data; BL-2750 adds the options. The HTTP server references `Surl.PrivacyPass` under ADR-0224's table row.

Oracle: specification (ADR-0210): RFC 9578 sections 4 and 6 (directory fields, media types, the `400` for a request it cannot parse or a key ID it does not hold).

## Acceptance criteria

- [x] The directory lists `issuer-request-uri` and the token key with `token-type: 2`, in RFC 9578's JSON (a test).
- [x] A `TokenRequest` built in the test is answered with a `TokenResponse` that finalizes to a valid token (a test).
- [x] A wrong media type, a wrong token type and an unknown key ID each get the RFC's answer (tests).
- [x] The same HTTP server handler is added in `Http3ApplicationProtocol` and issues over HTTP/3 (a test). The `PrivacyPassEvent` is BL-2810's.
- [x] Without the opt-in, the paths are served as before (a test).
- [x] A configured `-u` login judges the request path and not the directory; `refuse-login` and a path-scoped `error` fault apply to the request path (tests).
- [x] `405` with `Allow`, `413` and the `500` `issuance failed` for a blind signature that fails the RSA check each get ADR-0224's answer, with a fixed text and no echo (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built with RFC 9578 section 4 (directory, Cache-Control: max-age=86400), section 6.2 (422 for an unsupported type, an unknown truncated key ID, a wrong-size or out-of-range blinded message) and section 8.3 (media types), read from the downloaded RFC text. The directory is answered by PrivacyPassDirectoryHandler before the login (anonymous; a fault rule's chosen error first); the request path by HttpRequestAnswerer.PrivacyPass.cs after the login and fault rules, and after routes. efuse-login is the login session's own fault and so applies to the request path through the -u login; here the login is stood in by a challenging policy. The wrong-media-type and Accept 415 is Surl's choice (ADR-0224 Log).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): the request path is judged by the instance's `-u` login when configured (`refuse-login` applies; the directory is anonymous); statuses are `415` wrong media type, `400` a body that is not 259 bytes, another token type, or a key ID byte that is not the key's, `405` with `Allow` for other methods, `413` over 1 KiB, `500` `issuance failed` when the blind signature fails the RSA check; `delay`, `drop` and `error` with `path=` apply to both paths; default request path `/privacy-pass/token-request`, `Cache-Control: max-age=86400` on the directory. The event criterion moves to BL-2810 (the event kind and store are built there), so this task publishes nothing new.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The HTTP server serves the Privacy Pass issuer directory and signs type 2 token requests over HTTP/1.1, HTTP/2 and HTTP/3
