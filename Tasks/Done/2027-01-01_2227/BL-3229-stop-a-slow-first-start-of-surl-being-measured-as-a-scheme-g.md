---
id: BL-3229
title: Stop a slow first start of surl being measured as a scheme gap
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Gap/Tools/Measure-SchemeGap.ps1]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3229 — Stop a slow first start of surl being measured as a scheme gap

## Goal

A gap analysis does not report a scheme as `gap` only because the first start of a freshly built `surl` was slow.

## Context

On 2026-12-31 (UTC 2027-01-01_0426, commit `17b0306ee`, win-x64) `Gap/Tools/Measure-SchemeGap.ps1` measured `dict`,
the first scheme it tries, as `gap`: "reported no listening line within 30 s". The same `surl.exe` then started in about
1 s three times, and the next run measured `dict` as `match`. A run straight after a build would have filed a false
finding. The likely cause is a cold start (first load of new files, perhaps a virus scan); it was not proven.

For example, start the executable once (`--version`) before the first scheme is measured, or try a scheme that timed out
once more.

## Acceptance criteria

- [x] A scheme whose first start passes the timeout but whose next start reports listening measures `match`.
- [x] A scheme that never reports listening still measures `gap`, with its exit code and message.
- [x] Both are shown with a stand-in executable or script, not by waiting for a real cold start, and the task's Notes say how.

## Notes

`Measure-Scheme` now starts surl a second time when the first start was still running after the timeout with no listening
line; a surl that exited is not started again. Start-first with `--version` was not chosen: a retry also covers a slow
start that is not the first one.

Shown on 2026-12-31 with a stand-in batch file given as `-SurlPath`, with `-TimeoutSeconds 3`, a builds file naming
`dict ftp http`, no exclusions and `-OutputPath` in the scratchpad. The stand-in reads the scheme from its argument and
logs each start. For `dict` the first start writes a marker file and then waits on `set /p` (standard input, which the
script never closes, so no child process holds the pipes); a start that finds the marker prints
`Listening on dict://127.0.0.1:1234/` first. For `http` it only writes to stderr and waits. For `ftp` it writes to stderr
and exits 7. Results: `dict` `match` after 2 starts; `http` `gap`, `exitCode` null, message kept, after 2 starts;
`ftp` `gap`, `exitCode` 7, message kept, after 1 start.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Measure-SchemeGap.ps1 starts a timed-out surl once more, so a slow first start is not measured as a gap
