---
id: BL-2297
title: Refuse a buffered line longer than the line limit in CrlfLineReader
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2297 — Refuse a buffered line longer than the line limit in CrlfLineReader

## Goal

`CrlfLineReader` answers `LineTooLong` for every line longer than `ExchangeLimits.MaxLineBytes`, also one whose bytes were buffered by a counted run or a body read.

## Context

Found while building BL-2284, from reading `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`; no test has reproduced it yet. A line read never buffers past `MaxLineBytes`, but `ReadCountedRunAsync`, `ReadCountedRunUnderLineClockAsync` and `ReadDotStuffedBodyAsync` read as much as the buffer holds (at least 1024 bytes). `TakeBufferedLine` returns any buffered line that has its CRLF without checking its length, so with `--max-line` below the buffer's size, a line sent right behind a literal or a body can be longer than the limit and still be returned. The class's XML docs say a line is at most `MaxLineBytes` bytes, its CRLF included (ADR-0006, section 1). Start with a failing test.

Stand-in: a test that sets a small `--max-line` gets the same refusal however the bytes were split across reads. No new store, event or fault.

## Acceptance criteria

- [x] Tests show a line one byte past `MaxLineBytes`, received in the same read as the counted run or the dot-stuffed body before it, answered `LineTooLong` by `ReadLineAsync` and by `ReadLineUnderLineClockAsync`; a line exactly at the limit is still read.
- [x] A limit of 0 still reads a line of any length.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.LineProtocol.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

Fixed in `TakeBufferedLine`: a buffered line whose length with CRLF exceeds a non-zero `MaxLineBytes` is `LineTooLong`; tests added in `CrlfLineReaderTests`.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Buffered lines past the limit are refused
