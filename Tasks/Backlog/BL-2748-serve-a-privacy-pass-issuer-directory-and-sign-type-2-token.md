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
completed:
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

- [ ] The directory lists `issuer-request-uri` and the token key with `token-type: 2`, in RFC 9578's JSON (a test).
- [ ] A `TokenRequest` built in the test is answered with a `TokenResponse` that finalizes to a valid token (a test).
- [ ] A wrong media type, a wrong token type and an unknown key ID each get the RFC's answer (tests).
- [ ] The event stream shows each token issued, as ADR-0224 names it (a test).
- [ ] Without the opt-in, the paths are served as before (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
