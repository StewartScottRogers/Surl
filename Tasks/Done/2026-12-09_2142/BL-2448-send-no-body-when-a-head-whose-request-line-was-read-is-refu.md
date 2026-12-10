---
id: BL-2448
title: Send no body when a HEAD whose request line was read is refused for a malformed header line
priority: high
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.HttpServing.UnitLibrary, Surl.HttpServing.UnitTests]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2448 — Send no body when a HEAD whose request line was read is refused for a malformed header line

## Goal

A `HEAD` request refused with 400 because a header line is malformed (a name with a space, or an obsolete folded line) gets the 400 head only, never a body.

## Context

Found by the 2026-12-07 conformance audit against pinned upstream curl 8.21.0 (reference build). `curl -sS -v -I -u alice:secret -H "Bad Name: x" http://127.0.0.1:21080/share/big.txt` exits 0, but a raw socket read of `HEAD /share/big.txt HTTP/1.1\r\nHost: x\r\nBad Name: x\r\n\r\n` returns the head with `Content-Length: 16` and `Connection: close`, then the 16 bytes `400 Bad Request\n`. The same happens for a folded line (`X: y\r\n z`). curl does not notice only because of `Connection: close`; a client that reused the connection would read the bytes as the next response.

RFC 9110 §9.3.2 and ADR-0186 decision 3 ("Never a body" for `HEAD`) say no body. A `HEAD` with no `Host`, or with two `Content-Length` fields, already gets no body correctly.

Cause: commit d49ba2179 (BL-2352) passes `isHead: false` on the "head could not be read" path even when the request line, and so the method, was read. `Surl.HttpServing.UnitLibrary/CLAUDE.md` records that as intended, but no ADR does.

Where to start:
- `Protocols/Http/Surl.HttpServing.UnitLibrary/Http1RequestResponder.cs`: the head-not-read refusal, `StandardRefusal(..., isHead: false)`.
- `Protocols/Http/Surl.HttpServing.UnitLibrary/HttpConnectionReader.cs`: has to report the method once the request line has been read.
- `Protocols/Http/Surl.HttpServing.UnitLibrary/CLAUDE.md`: the note that records the old behaviour.

## Acceptance criteria

- [x] A unit test sends `HEAD / HTTP/1.1\r\nHost: x\r\nBad Name: x\r\n\r\n` and asserts the response is a 400 head with no bytes after the blank line.
- [x] A unit test does the same for an obsolete folded header line.
- [x] A `GET` refused for the same malformed line still gets its 400 body.
- [x] A request whose request line itself cannot be read still gets the 400 body, since its method is unknown.
- [x] `Surl.HttpServing.UnitLibrary/CLAUDE.md` no longer says the method is ignored on this path.
- [x] Line and branch coverage of `Surl.HttpServing.UnitLibrary` stay at 100%.

## Notes

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. A HEAD refused for a malformed header line gets the 400 head and no body
