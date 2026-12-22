---
id: BL-2907
title: Fail, not hang, when an --aihelp example's server start is refused
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Console.UnitTests/CommandLineRunnerAiHelpTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2907 — Fail, not hang, when an --aihelp example's server start is refused

## Goal

`CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` fails with the refusal text when an example's server start is refused, instead of waiting forever for its listener.

## Context

2026-12-12, BL-2673: a compression example that seeds `compression_dictionaries:add_dictionary` ran in a worktree without BL-2893. `surl` refused the start ("no store named 'compression_dictionaries' is held by this instance") and exited. The test harness kept waiting for the listener to come up, so `Surl.Console.UnitTests` hung for about 70 minutes and stalled the lane. Any future example whose start is refused hangs the same way.

Start in `Application/Surl.Console.UnitTests/CommandLineRunnerAiHelpTests.cs`, where the example runner waits for the listener. The wait must also end when the run finishes (its task completes) before the listener is up, and must be bounded by a deadline from the injected `TimeProvider` or a cancellation token. Never `Thread.Sleep`.

## Acceptance criteria

- [x] When an example's `surl` run completes before its listener starts, the test fails at once, and its message holds the run's exit code and standard error.
- [x] The listener wait has a deadline, so a start that never completes and never listens fails the test instead of hanging.
- [x] A test proves both cases with a deliberately refused start, for example an example seeding a store the instance does not hold, and it finishes in seconds.
- [x] Whole-solution `dotnet build -warnaserror` is clean and the fast suite is green.

## Notes

Added WaitForListenerOrFailAsync to the test harness: Task.WhenAny(listener, run) bounded by a 60 s TimeProvider deadline; three tests cover refused start, deadline and normal listen.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Console aihelp example harness fails at once with exit code and stderr on a refused start, and at a 60 s deadline otherwise
