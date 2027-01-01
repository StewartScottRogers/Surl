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
completed:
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

- [ ] A scheme whose first start passes the timeout but whose next start reports listening measures `match`.
- [ ] A scheme that never reports listening still measures `gap`, with its exit code and message.
- [ ] Both are shown with a stand-in executable or script, not by waiting for a real cold start, and the task's Notes say how.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
