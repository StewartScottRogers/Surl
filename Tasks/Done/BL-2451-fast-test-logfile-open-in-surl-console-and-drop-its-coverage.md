---
id: BL-2451
title: Fast-test LogFile.Open in Surl.Console and drop its coverage exclusion
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Console, Application/Surl.Console.UnitTests]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2451 — Fast-test LogFile.Open in Surl.Console and drop its coverage exclusion

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Console` reports 100% line and 100% branch with `LogFile.Open` measured by
fast tests instead of excluded.

## Context

Coverage audit of `factory/phase-1` at 17d97f4ca (2026-12-07): `Surl.Console` reads 100 / 100 across 45 members. Its
one exclusion is `LogFile.Open` at `Application/Surl.Console/LogFile.cs:23`, with
`[ExcludeFromCodeCoverage(Justification = "Opens a file on disk; covered by the integration tests in LogFileTests.")]`.
That justification does not say why no fast test can reach the member. Fast tests in this same test project already
write files under the temporary directory (`CommandLineRunnerTlsTests`, `CommandLineRunnerAiHelpTests`).
`Application/Surl.Console.UnitTests/LogFileTests.cs` holds three `Integration` tests:
`Open_Append_KeepsWhatTheFileHeldAndWritesEachLineAtOnce`, `Open_Create_TruncatesTheFile` and
`Open_MissingDirectory_ThrowsDirectoryNotFoundException`.

## Acceptance criteria

- [x] `[ExcludeFromCodeCoverage]` is removed from `LogFile.Open`, and `Application/Surl.Console/LogFile.cs` no longer
      uses it.
- [x] The three `LogFileTests` tests run as fast tests (no `Integration` category) on files under
      `Path.GetTempPath()`, platform-neutral, and still assert what they assert today.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Console` (after a full run) shows `LogFile.Open` at 100% line and
      `Surl.Console` at 100 / 100, and its exclusions section lists nothing under `Application\Surl.Console`.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`. No production change beyond removing the attribute.

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. LogFile.Open measured by fast tests; Surl.Console 100/100 with no exclusions
