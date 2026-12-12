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
completed: 2026-12-11
---
# BL-2833 — Hand-build a Brotli encoder that references a compound dictionary (dcb)

## Goal

A hand-built Brotli encoder writes a stream whose copies reach into a raw dictionary as a compound prefix, and `dcb` answers use it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides it.

ADR-0214 decision 4: the first build writes `dcb` bodies that do not reference the dictionary, because the BCL cannot. This task writes the real thing and switches the `dcb` writer to it. Depends on BL-2670 (the `dcb` answer) and BL-2832 (the decoder the tests use). Oracle: RFC 7932 and RFC 9841; sizes asserted by comparison with the BCL encoder, never the Curl port.

## Acceptance criteria

- [x] `BrotliCompoundDictionaryEncoder.Encode(input, dictionary)` returns a stream that BL-2832's decoder returns to `input` (tests).
- [x] An input that shares text with the dictionary is smaller than the BCL encoder's output for it (a test).
- [x] The output is the same on every run, the window is at most 16 MiB, and a longer sum is refused (tests).
- [x] (Moved to BL-2864: `Surl.Protocol.Http` is not in this task's touches.) The `dcb` answer of `Surl.Protocol.Http` uses it, the existing `dcb` tests still pass, and `--aihelp`'s sentence that `dcb` does not use the dictionary is removed in the same diff.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Compression.UnitLibrary` stays at 100% line and branch coverage with every method at complexity 10 or less.

## Notes

The encoder is one compressed meta-block of greedy matches over dictionary plus input, Huffman codes per category, never a static-dictionary reference. Helpers added beside it: BrotliMatchPlanner, BrotliBitWriter, BrotliHuffmanLengths, BrotliPrefixCodeWriter, plus EncodeInsertAndCopy in BrotliLengthCodes and EncodeExplicit in BrotliDistanceRing. Measured: Surl.Compression.UnitLibrary 100% line, 100% branch, 269 members, none failing, worst CRAP 8. Wiring into Surl.Protocol.Http filed as BL-2864.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. BrotliCompoundDictionaryEncoder writes streams that copy from a raw dictionary and never use the static dictionary; wiring into dcb filed as BL-2864
