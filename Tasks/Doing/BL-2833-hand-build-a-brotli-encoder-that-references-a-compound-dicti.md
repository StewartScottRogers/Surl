---
id: BL-2833
title: Hand-build a Brotli encoder that references a compound dictionary (dcb)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2670, BL-2832]
touches: [Foundation/Surl.Compression.UnitLibrary/BrotliCompoundDictionaryEncoder.cs, Foundation/Surl.Compression.UnitLibrary/CLAUDE.md, Foundation/Surl.Compression.UnitTests/BrotliCompoundDictionaryEncoderTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2833 — Hand-build a Brotli encoder that references a compound dictionary (dcb)

## Goal

A hand-built Brotli encoder writes a stream whose copies reach into a raw dictionary as a compound prefix, and `dcb` answers use it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides it.

ADR-0214 decision 4: the first build writes `dcb` bodies that do not reference the dictionary, because the BCL cannot. This task writes the real thing and switches the `dcb` writer to it. Depends on BL-2670 (the `dcb` answer) and BL-2832 (the decoder the tests use). Oracle: RFC 7932 and RFC 9841; sizes asserted by comparison with the BCL encoder, never the Curl port.

## Acceptance criteria

- [ ] `BrotliCompoundDictionaryEncoder.Encode(input, dictionary)` returns a stream that BL-2832's decoder returns to `input` (tests).
- [ ] An input that shares text with the dictionary is smaller than the BCL encoder's output for it (a test).
- [ ] The output is the same on every run, the window is at most 16 MiB, and a longer sum is refused (tests).
- [ ] The `dcb` answer of `Surl.Protocol.Http` uses it, the existing `dcb` tests still pass, and `--aihelp`'s sentence that `dcb` does not use the dictionary is removed in the same diff.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Compression.UnitLibrary` stays at 100% line and branch coverage with every method at complexity 10 or less.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
