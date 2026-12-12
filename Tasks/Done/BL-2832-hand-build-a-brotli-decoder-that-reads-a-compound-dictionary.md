---
id: BL-2832
title: Hand-build a Brotli decoder that reads a compound dictionary, to verify dcb bodies
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2668]
touches: [Foundation/Surl.Compression.UnitLibrary/BrotliCompoundDictionaryDecoder.cs, Foundation/Surl.Compression.UnitLibrary/CLAUDE.md, Foundation/Surl.Compression.UnitTests/BrotliCompoundDictionaryDecoderTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2832 — Hand-build a Brotli decoder that reads a compound dictionary, to verify dcb bodies

## Goal

A hand-built Brotli decoder (RFC 7932 with RFC 9841's compound dictionary) decodes a stream that references a dictionary as a raw prefix, so tests can check a `dcb` body.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides it.

The BCL `BrotliDecoder` takes no dictionary (ADR-0214 Context), so a body that references one cannot be decoded with it. Scope: the decoder reads every stream BL-2833's encoder writes and every stream the BCL `BrotliEncoder` writes at qualities 0 to 11 with windows to 22 bits. The built-in static dictionary (122,784 bytes) is needed for a complete decoder; if it cannot be reproduced exactly from RFC 7932 appendix A in this task, split it into its own task with `task-planner` and file the remainder, never widening this one. Oracle: RFC 7932 and RFC 9841; a stream from the BCL encoder is the only cross-check, never the Curl port.

## Acceptance criteria

- [x] A stream written by `BrotliEncoder` at several qualities and window sizes decodes to its input (tests).
- [x] A stream whose copies reach into a supplied raw dictionary decodes with it and is refused without it (a test with a stream written by hand from RFC 9841).
- [x] A malformed stream is refused with `DecompressionRefusedException` and never throws another type or reads out of range (tests).
- [x] The output is bounded by the caller's limit (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Compression.UnitLibrary` stays at 100% line and branch coverage with every method at complexity 10 or less.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Hand-built Brotli decoder with compound dictionary landed; Surl.Compression.UnitLibrary measured 100% line and branch, 0 failing members
