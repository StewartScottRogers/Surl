---
id: BL-3148
title: Measure which of pinned curl's URL schemes surl serves and add them to the gap data
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3146]
touches: [Gap/Tools/Measure-SchemeGap.ps1, Gap/Measurements/protocols.json, Gap/Baselines/scheme-exclusions.json, Gap/Tools/Export-GapDashboardData.ps1, Gap/Tools/Test-ExportGapDashboardData.ps1, Gap/Tools/Fixtures, Gap/README.md, Gap/Gap.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3148 — Measure which of pinned curl's URL schemes surl serves and add them to the gap data

## Goal

The dashboard has a `protocols` area measured by starting surl once for each scheme a pinned curl build lists.

## Context

Schemes: the union of the `protocols` fields of the `curl` entries in `UpstreamCurlBuilds.json`. For each, start a
built `surl` on `<scheme>://127.0.0.1:0` (with whatever options that scheme needs, such as a certificate; see
`surl --aihelp <topic>`), wait for its listening line, then stop it by its own process ID. `file`, `ipfs` and
`ipns` are excluded in `scheme-exclusions.json`, each with its reason. The measurement JSON is committed and names
the commit and platform measured, so the publishing job builds nothing. `match` here means surl listens for the
scheme; it is not proof of behaviour, and the dashboard data and README say so.

## Acceptance criteria

- [x] `Gap/Measurements/protocols.json` lists every scheme of that union once, with its state and reason, plus commit, platform and date.
- [x] A scheme surl refuses or never reports listening for is `gap`, with surl's exit code and message.
- [x] The exporter adds the area from the file; a platform with no protocols measurement shows it as not measured.
- [x] `Test-ExportGapDashboardData.ps1` covers a match, a gap and an excluded scheme and exits 0.

## Notes

- win-x64 at d34040c6: 26 match, 0 gap, 3 excluded (file, ipfs, ipns). scp and sftp need --throwaway-hostkey and the TLS schemes --self-signed; without the host key option surl exits 2.
- Gap/Gap.projitems globs every file, so it needed no change. The gap and unmeasured paths are covered by Gap/Tools/Fixtures/protocols.json.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. the dashboard has a protocols area: surl listens for all 26 servable schemes of pinned curl on win-x64, 3 excluded
