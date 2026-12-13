---
id: BL-2817
title: Read a PROPFIND body under a login that checks the body
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-2652]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2817 — Read a PROPFIND body under a login that checks the body

## Goal

A `PROPFIND` request whose login checks the body (`BodyCheck`, such as Digest `qop=auth-int`) is answered from the body the client sent, not as an empty allprop request.

## Context

BL-2652 (78f0ccd61) wired WebDAV into `HttpRequestAnswerer.WebDav.cs`. Its note in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md` says the body check consumes the request body before the WebDAV dispatch reads it. So a `PROPFIND` with a `prop` or `propname` body is answered as allprop. A client that asks for one property gets every property, which does not match what RFC 4918 section 9.1 says the client asked for.

Keep the bytes the body check read, within the same 1 MiB `PROPFIND` cap, and hand them to the WebDAV dispatch. Do not read the body twice from the stream.

## Acceptance criteria

- [ ] A test sends a `PROPFIND` with a `prop` body under a body-checking login and gets a `207` with only the asked property.
- [ ] A body over the 1 MiB cap under a body-checking login is still refused, as it is without one.
- [ ] The CLAUDE.md note about the empty body is removed.
- [ ] `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
