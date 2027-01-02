---
id: BL-3232
title: Reserve thread-pool threads for timed tests in every test project
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [MSTestSettings.cs, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3232 — Reserve thread-pool threads for timed tests in every test project

## Goal

No test project's `[Timeout]` tests time out because MSTest's parallel workers hold every thread-pool thread.

## Context

BL-3231 found that MSTest runs a test with `[Timeout]` as `Task.Run(...).Wait(timeout)` from a parallel worker that is itself a
pool thread (`ThreadOperations.ExecuteWithThreadPool`, MSTest 4.5.3), so with one worker per processor the pool can fill with
waiting threads. It was fixed for one project only, with `TimedTestThreadPoolReserve.cs` in
`Surl.Extended.Protocol.WireGuard.UnitTests`. Many other test projects use `[Timeout]` and share the root `MSTestSettings.cs`.
Moving the reserve there covers them all.

## Acceptance criteria

- [x] The root `MSTestSettings.cs`, or a file every test project links, raises the thread pool's minimum, and the WireGuard
      project's own copy is gone.
- [x] The whole fast suite passes.

## Notes

- The reserve is a root file of its own, `TimedTestThreadPoolReserve.cs`, linked by `Directory.Build.props` into every
  `*UnitTests` project, not a class in `MSTestSettings.cs`: the three Conformance test projects remove the root
  `MSTestSettings.cs` for their own capped one, and two of them would have had no reserve.
- It only raises the minimum (`Math.Max`), so `Surl.Conformance.UnitTests`' `ThreadPoolSetup` (512) still wins there.
- No test was found that depends on the pool's default minimum.
- `Get-AffectedProjects.ps1` lists the new file as solution-wide, since no project folder holds it.
- Whole fast suite on Windows: 109 test projects, 43117 passed, 13 skipped, 0 failed.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Every test project links TimedTestThreadPoolReserve.cs, which raises the thread pool's minimum
