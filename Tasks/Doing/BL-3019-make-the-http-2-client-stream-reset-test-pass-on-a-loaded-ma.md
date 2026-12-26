---
id: BL-3019
title: Make the HTTP/2 client stream reset test pass on a loaded machine
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-12-26
completed:
---
# BL-3019 — Make the HTTP/2 client stream reset test pass on a loaded machine

## Goal

`ServeAsync_ClientResetsTheStream_AbortsTheHandlersRead` passes however busy the machine is.

## Context

During BL-3016 on 2026-12-26 it failed once in a whole fast-suite run on a heavily loaded Windows machine (`Protocols/Http/Surl.Http2.UnitTests/Http2ExtendedConnectTests.cs`, line 169), and passed when its project and then the whole suite were run again. No C# had changed. The cause is not yet known.

## Acceptance criteria

- [ ] The Notes say why the test can fail, from a run or a reading that shows it.
- [ ] The test no longer depends on how quickly anything runs, and `Surl.Http2.UnitTests` passes.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
