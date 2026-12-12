---
id: BL-2670
title: Answer dcb and dcz content encodings for a matched dictionary
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2669, BL-2835]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2670 — Answer dcb and dcz content encodings for a matched dictionary

## Goal

When a dictionary matched and `Accept-Encoding` offers `dcb` or `dcz`, the answer body is that coding: the RFC 9842 header, the dictionary's SHA-256, then a Brotli or Zstandard stream. The answer carries `Content-Encoding` and `Vary: Accept-Encoding, Available-Dictionary`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides how far the dictionary is used. BL-2669 matches the dictionary.

Building blocks:
- Brotli: `System.IO.Compression.BrotliEncoder`.
- Zstandard: `Surl.Compression`'s `ZstdFrameEncoder` (a horizontal library the HTTP server may reference).

Oracle: specification (ADR-0210), RFC 9842's `dcb` and `dcz` sections. The fixed magic bytes and the 32-byte hash follow them exactly. Each test decodes the body back: Brotli with `BrotliDecoder`, Zstandard with `ZstdFrameDecoder`, using the dictionary where ADR-0214 says the encoder uses it.

## Acceptance criteria

- [x] A `dcb` answer starts with RFC 9842's `dcb` magic and the dictionary's SHA-256, and the rest decodes to the file (a test).
- [x] A `dcz` answer starts with RFC 9842's `dcz` magic and the hash, and the rest decodes to the file (a test).
- [x] The preference between `dcb` and `dcz` when both are offered follows ADR-0214, and with neither offered the file is served as before (tests).
- [x] The `dcz` body's history is the dictionary as a raw prefix (BL-2835): it is smaller than the same page without it when they share text, and decodes with `ZstdFrameDecoder` given the dictionary (a test). `dcb` first writes a valid Brotli stream that does not reference the dictionary (ADR-0214 decision 4); a test says so, and BL-2833 switches it.
- [x] The answer is made only for a whole `200` file of at most 4 MiB with a dictionary of at most 1 MiB; a `Range` request, a route, an error or a larger file is served as before, and `Accept-Encoding` qualities decide the coding with `dcz` winning a tie (tests).
- [x] `Vary` has `Accept-Encoding, Available-Dictionary` (merged with an existing `Vary`) on every `200`, `304` and `HEAD` answer under any dictionary's `match`, compressed or not (tests).
- [x] `Content-Length` matches the encoded body over HTTP/1.1, and HTTP/2 and HTTP/3 carry the same body (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in CompressionDictionaryHandler and CompressionDictionaryCoding; ADR-0214 Amendment 2 records RFC 9841 (a plain Brotli stream is a valid dcb body; quality 1 avoids static-dictionary words) and the decisions made. A HEAD gets Vary and no coding (follow-up BL-2862). Measured: Surl.Protocol.Http.UnitLibrary line 100, branch 100, worst CRAP 10, 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-11: Amended by ADR-0214 (BL-2668): see the criteria and Context; the ADR is the design.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. dcz and dcb answers for a matched dictionary with Vary, over HTTP/1.1, HTTP/2 and HTTP/3; ADR-0214 Amendment 2
