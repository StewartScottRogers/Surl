---
id: BL-2862
title: Answer a HEAD of a dictionary-compressed file with the dcz or dcb head
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2670]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2862 — Answer a HEAD of a dictionary-compressed file with the dcz or dcb head

## Goal

A `HEAD` that names a dictionary and offers `dcz` or `dcb` gets the head the `GET` would get: `Content-Encoding`, the encoded `Content-Length`, the coded `ETag` and `Vary`.

## Context

BL-2670 gave a `HEAD` `Vary` only (ADR-0214 Amendment 2, decision 3): `CompressionDictionaryHandler` sees no body or mapping for it. The head must match the `GET`'s (RFC 9110 section 9.3.2) without re-running the login or the share rules.

## Acceptance criteria

- [x] A `HEAD` with the same request fields as a `dcz` or `dcb` `GET` carries that `GET`'s `Content-Encoding`, `Content-Length`, `ETag` and `Vary` and no body, over HTTP/1.1, HTTP/2 and HTTP/3 (tests).
- [x] The library stays at 100% line and branch coverage and `dotnet build -warnaserror` is clean.

## Notes

HttpAnswer.HeadSource (HttpServing) carries the whole file of a HEAD answer; CompressionDictionaryHandler encodes it as for a GET and drops the body. ADR-0214 Amendment 4. Measured: Surl.Protocol.Http.UnitLibrary and Surl.HttpServing.UnitLibrary 100% line and branch, 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A HEAD of a dictionary-coded file gets the GET's dcz or dcb head over HTTP/1.1, HTTP/2 and HTTP/3
