---
id: BL-3204
title: Play upstream rtspd's rtp: server command in the RTSP server half for libtest case 571
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Rtsp.UnitLibrary, Protocols/Http/Surl.Protocol.Rtsp.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3204 — Play upstream rtspd's rtp: server command in the RTSP server half for libtest case 571

## Goal

Upstream case 571 runs instead of skipping `servercmd-unsupported:rtp:` where the libtests binary is pinned.

## Context

Found by BL-3199, which composed `RtspUpstreamTestCaseServer` without this command (ADR-0080, amendment of 2026-12-30). Upstream's `tests/server/rtspd.c` at tag `curl-8_21_0` reads `rtp: part <n> channel <c> size <s> [size_err <e>]` lines and, after the reply of part `<n>`, sends a `$` frame per line: channel, 16-bit length `s + e`, then `s` bytes (rounded as rtspd fills them) of its repeated `$_1234\n\0Rsdf`. Read the file for the exact bytes before writing tests.

## Acceptance criteria

- [x] The RTSP server half implements `rtp:` as `rtspd.c` does, `UpstreamTestCaseServerCommands` lists it for `rtsp`, and unit tests pin the frame bytes.
- [x] A ci.yml run shows case 571 not skipped `servercmd-unsupported:rtp:`, and if it fails it has a task.

## Notes

- Done with BL-3186 (ADR-0080, amendment of 2026-12-31). Only the ci.yml criterion is left.

- 2026-12-31: [CI run 52938475663](https://github.com/StewartScottRogers/Surl/actions/runs/52938475663) (commit `1bff7638`): case
  571 passes on `linux-x64` and is listed.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Needs a ci.yml run on factory/phase-1 showing case 571 is not skipped; the code landed with BL-3186.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. CI run 52938475663: case 571 passes on linux-x64
