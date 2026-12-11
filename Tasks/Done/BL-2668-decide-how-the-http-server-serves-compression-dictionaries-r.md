---
id: BL-2668
title: Decide how the HTTP server serves compression dictionaries (RFC 9842)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0214-the-http-server-serves-compression-dictionaries.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2668 — Decide how the HTTP server serves compression dictionaries (RFC 9842)

## Goal

ADR-0214 decides how `surl` does two things for a test: marks chosen files `Use-As-Dictionary`, and answers a request whose `Available-Dictionary` matches with a `dcb` (Brotli) or `dcz` (Zstandard) dictionary-compressed body.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. Waiting on it: `compression-dictionary-receive-a-dictionary-compressed-response` with its C# twin (`SurlServerOptions` settings) and agent twin (a `start_server` opt-in; "today `get_exchanges` shows no `Use-As-Dictionary`").

Oracle: specification (ADR-0210), RFC 9842 (Compression Dictionary Transport), with RFC 9110 for `Vary` and content coding. Pinned upstream curl 8.21.0's reference build (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778; `--help all` read 2026-12-11) lists no dictionary support, and its `--compressed` offers no `dcb` or `dcz`. It can still send `Available-Dictionary` and `Accept-Encoding: dcb, dcz` with `-H`, and receive the encoded body as is; BL-2674 pins that.

Building blocks:
- Brotli is `System.IO.Compression.BrotliEncoder` (BCL).
- Zstandard is `Surl.Compression`'s hand-built `ZstdFrameEncoder`.

Decide whether the encoders really use the dictionary as a prefix (smaller output) or write a valid stream that does not reference it. RFC 9842 allows both, since the decoder only needs the header's hash to match. Weigh BCL support for a Brotli custom dictionary on .NET 10.

## Acceptance criteria

- [x] `ADR-0214-the-http-server-serves-compression-dictionaries.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the option (planning name `--compression-dictionary`), its grammar (which paths are dictionaries, their `match`, `match-dest` and `id`), and which paths are compressed against them;
  - the `dcb` and `dcz` header formats and how far the dictionary is used;
  - the `Vary` value;
  - what happens on a hash mismatch (serve identity).
- [x] Stand-in: the ADR states that dictionaries come from the shared content store, so a test can replace one with `put_file`, and what a test observes (the exchange bytes; any event). It also says how faults apply.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach, and the http `--aihelp` topic.
- [x] `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0214 decides compression-dictionary serving; files BL-2832 to BL-2835
