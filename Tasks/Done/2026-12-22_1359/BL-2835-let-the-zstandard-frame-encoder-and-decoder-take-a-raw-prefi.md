---
id: BL-2835
title: Let the Zstandard frame encoder and decoder take a raw prefix dictionary
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2668]
touches: [Foundation/Surl.Compression.UnitLibrary/ZstdFrameEncoder.cs, Foundation/Surl.Compression.UnitLibrary/ZstdFrameDecoder.cs, Foundation/Surl.Compression.UnitLibrary/ZstdSequenceFinder.cs, Foundation/Surl.Compression.UnitLibrary/CLAUDE.md, Foundation/Surl.Compression.UnitTests/ZstdPrefixDictionaryTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2835 — Let the Zstandard frame encoder and decoder take a raw prefix dictionary

## Goal

`ZstdFrameEncoder` and `ZstdFrameDecoder` take an optional raw prefix dictionary, so a frame written against it is smaller and decodes only with it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides it.

Oracle: RFC 8878 (Zstandard); a raw-content dictionary is history before the input, with no `Dictionary_ID`. ADR-0214 decision 4: the window covers dictionary plus input, at most 8 MiB. Today the decoder refuses a frame that names a dictionary id and the encoder keeps no history before its input. Tests are written from the RFC's frame layout, never from the Curl port.

BL-2670's `dcz` answer waits for this task.

## Acceptance criteria

- [x] `Encode(input, prefix)` writes a frame that `Decode(frame, bound, prefix)` returns to the input, and a repetitive input that shares text with the prefix is smaller than `Encode(input)` (tests).
- [x] `Decode` without the prefix refuses a frame whose matches reach into it, with `DecompressionRefusedException` (a test); a frame with no `Dictionary_ID` and no such match still decodes as before.
- [x] An empty prefix gives the bytes `Encode(input)` gives (a test), and the output is the same on every run (a test).
- [x] The window written is at least prefix plus input and at most 8 MiB; a larger sum is refused (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Compression.UnitLibrary` stays at 100% line and branch coverage with every method at complexity 10 or less.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Zstandard encoder and decoder take a raw prefix dictionary; coverage 100/100 measured
