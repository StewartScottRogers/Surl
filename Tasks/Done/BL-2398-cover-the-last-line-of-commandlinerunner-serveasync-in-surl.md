---
id: BL-2398
title: Cover the last line of CommandLineRunner.ServeAsync in Surl.Console
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Console, Application/Surl.Console.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2398 — Cover the last line of CommandLineRunner.ServeAsync in Surl.Console

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Console` reports 100% line and 100% branch coverage, up from 99.61% line and
100% branch, on every run.

## Context

Coverage audit of `factory/phase-1` at 224e673a3 (2026-12-05, `Measure-CodeQuality.ps1`, fast tests):

| Member | Declared at | Cx | CRAP | Line % | Uncovered line |
| --- | --- | ---: | ---: | ---: | --- |
| `CommandLineRunner.ServeAsync` (`async`) | `Application/Surl.Console/CommandLineRunner.cs:262` | 6 | 6 | 96.3 | 294 |

- Line 294 is the closing brace of `using (logStreams)`, which also ends the scope of
  `await using var writeOut = commandLine.WriteOut is { } format ? new WriteOutPrinter(...) : null;`. Lines 290 to
  293 (the `serving.ServeAsync` call and the `return`, both branch outcomes) are covered by
  `Surl.Console.UnitTests`; line 294 has 0 hits there and in `Surl.Conformance.UnitTests`.
- The closing brace is where the state machine resumes after an asynchronous `DisposeAsync`. A
  `WriteOutPrinter` whose `DisposeAsync` completes synchronously, or `writeOut` being null, never resumes there.
  `CommandLineRunnerLogTests.RunAsync_WriteOut_PrintsTheFormatToStdoutOnceAfterTheExchangeAndWarnsOfAnUnknownVariable`
  runs with `-w` and still leaves it at 0, so the hit depends on whether the printer's disposal awaits anything
  unfinished. Start by reading `WriteOutPrinter.DisposeAsync` (`Application/Surl.Console/WriteOutPrinter.cs`).

## Acceptance criteria

- [x] A named fast test in `Surl.Console.UnitTests` makes `ServeAsync` resume after an asynchronous disposal of the
      `--write-out` printer (or of the log streams), and asserts what that disposal must still deliver (for example
      the last `--write-out` line on stdout).
- [x] Two consecutive `Measure-CodeQuality.ps1 -Library Surl.Console` runs (each with its test run) both report
      `CommandLineRunner.ServeAsync` at 100% line, so the hit does not depend on timing.
- [x] No `[ExcludeFromCodeCoverage]` is added; `Surl.Console` shows 100 / 100.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`. If the disposal can never be asynchronous, say so in the Log with
  the evidence and make the scope end synchronously instead, keeping behaviour unchanged.
- Line 294 was not about asynchronous disposal. Reading the IL showed it is the fall-through out of the `await using`
  when the scope ends without its `return`, a branch no run can take because the body always returns. So the scope
  now ends by falling out and `return outcome...` follows it (production change in `CommandLineRunner.ServeAsync`).
- What a user sees is unchanged, kept not moved: `WriteFailure` writes only to the host's `error` writer, which no
  scope disposes (`LogStreams.Dispose` closes only files it opened; `WriteOutPrinter` disposes its subscription).
  Only the order differs: stdout's last `--write-out` line is drained before the stderr failure line. Pinned by
  `RunAsync_ServingFailsWithWriteOutAndLogFile_StillWritesTheExactFailureTextToStandardError`.
- Tests added in `CommandLineRunnerLogTests`: a gated stdout makes the printer's disposal asynchronous and asserts the
  last line is delivered; a throwing log stream runs the disposal on the failure path; the stderr text test above.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Surl.Console at 100/100; ServeAsync scope ends by falling out, with tests for async write-out disposal and the failure text
