---
id: BL-2266
title: Treat a line timeout too long for a timer as no timeout in CrlfLineReader
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-2252]
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2266 — Treat a line timeout too long for a timer as no timeout in CrlfLineReader

## Goal

`CrlfLineReader` treats a head timeout or `firstLineTimeout` too long for a timer as no
timeout, instead of throwing `ArgumentOutOfRangeException`.

## Context

- Requirement NFR-012. Builds on BL-2252, which adds the constructor overload taking
  `firstLineTimeout`.
- In `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`, `StartHeadTimeout`
  calls `new CancellationTokenSource(currentLineTimeout, timeProvider)`. A head timeout
  (`ExchangeLimits.HeadTimeout`) or `firstLineTimeout` above `uint.MaxValue - 1`
  milliseconds (4294967294, about 49.7 days) makes that throw
  `ArgumentOutOfRangeException`: at construction for the first line, or when a later line's
  clock starts. The XML `<exception>` doc of the four-argument constructor currently says so
  for `firstLineTimeout`.
- The precedent is `TimerDelay` and `MaxTimerDelay` in
  `Protocols/Http/Surl.HttpMessage.UnitLibrary/HttpConnectionReader.cs`: a value past
  `TimeSpan.FromMilliseconds(uint.MaxValue - 1.0)` becomes `Timeout.InfiniteTimeSpan`.
  Repeat the rule in this library, which references only
  `Surl.Protocol.Abstractions.UnitLibrary`.
- `--head-timeout` caps at 2147483.647 seconds (`OptionArgumentReader.ReadSeconds` in
  `Application/Surl.Cli.UnitLibrary`), below the timer's limit, so only an `ExchangeLimits`
  built in code, or a `firstLineTimeout` passed in code, can reach this.
- BL-2284 added `ReadLineUnderLineClockAsync` and `ReadCountedRunUnderLineClockAsync`:
  `ResumeLastLineClock` makes a timer from the time of the line before them (`lastLineClock`),
  so the same rule has to reach those reads.
- A negative `firstLineTimeout` other than `Timeout.InfiniteTimeSpan` is still refused with
  `ArgumentOutOfRangeException`.
- Stand-in: this affects a host that builds `ExchangeLimits` in code. It adds no store,
  event or fault; the injected `TimeProvider` lets a test see whether a timer is created.

## Acceptance criteria

- [x] Tests in `Surl.LineProtocol.UnitTests` show that through the three-argument
      constructor, with a head timeout above 4294967294 ms, neither construction nor reading
      a first and a later line throws, and the injected `TimeProvider` creates no timer.
- [x] Tests show the same through the four-argument constructor, for a `firstLineTimeout`
      above 4294967294 ms and for a later line under a head timeout above it.
- [x] A test shows that a time of exactly 4294967294 ms still creates a timer.
- [x] The XML docs of `CrlfLineReader` (class remarks, both constructors, and the
      `<exception>` text for `firstLineTimeout`) and the `CrlfLineReader` entry in
      `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CLAUDE.md` say that a time above
      4294967294 ms means no timeout.
- [x] `dotnet build -warnaserror` is clean and
      `dotnet test --filter "TestCategory!=Integration"` passes; no new test needs
      `TestCategory=Integration`.
- [x] `Measure-CodeQuality.ps1` shows 100% line and branch coverage for
      `Surl.LineProtocol.UnitLibrary`.

## Notes

- Rule: `TimerDelay` in CrlfLineReader maps a head timeout or firstLineTimeout above 4294967294 ms to infinite at construction, so every clock (including lastLineClock for the under-line-clock reads) sees infinite. Mirrors HttpConnectionReader.TimerDelay.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. CrlfLineReader treats a line timeout above 4294967294 ms as no timeout
