---
id: BL-2864
title: Switch the dcb answer to BrotliCompoundDictionaryEncoder and drop the --aihelp sentence
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2833, BL-2670]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2864 — Switch the dcb answer to BrotliCompoundDictionaryEncoder and drop the --aihelp sentence

## Goal

The `dcb` answer of `Surl.Protocol.Http` writes its body with `BrotliCompoundDictionaryEncoder.Encode(file, dictionary)`, so it references the dictionary and never the static dictionary.

## Context

Split from BL-2833 (the encoder, in `Surl.Compression`), whose touches did not include `Surl.Protocol.Http`. ADR-0214 decision 4 and Amendment 2: BL-2670 serves `dcb` with the BCL `BrotliEncoder` at quality 1 and relies on it never using static-dictionary words. The new encoder removes that reliance. The size cap in `Encode` is dictionary plus input at most 2^24 - 16 bytes (ADR-0214 caps the dictionary at 1 MiB and the file at 4 MiB, so it always fits).

## Acceptance criteria

- [x] The `dcb` answer uses `BrotliCompoundDictionaryEncoder`, and the existing `dcb` tests still pass; a test decodes the body with `BrotliCompoundDictionaryDecoder` given the dictionary and compares it to the file.
- [x] A `dcb` body for a file that shares text with the dictionary is smaller than the quality-1 BCL body for it (a test).
- [x] `--aihelp`'s sentence that `dcb` does not use the dictionary is removed in the same diff, and any `AiHelpProse` or `AiHelpExamples` text that describes the body is true of the new behaviour.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries keep their coverage gates.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. dcb answer uses BrotliCompoundDictionaryEncoder; --aihelp sentence removed
