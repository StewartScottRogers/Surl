---
id: BL-2575
title: State in the roadmap that the extended matrices name no open task and that v0.1.18 is the latest release
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Roadmap.md]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2575 — State in the roadmap that the extended matrices name no open task and that v0.1.18 is the latest release

## Goal

`Documentation/Planning/Roadmap.md` says only what is true on 2026-12-10: the extended-servers track is closed, and the release and package lines name `v0.1.18` as the latest release.

## Context

Planned from Stewart's request of 2026-12-10, "Plan the roadmap's still-open work into tasks". The planner found no open work in the roadmap, the product overview or the extended matrices; what it found is two stale statements.

1. **Extended servers track, "Status" bullet (lines 234 to 239).** It says "Not closed: 295 rows in 15 of the 20 matrices in `Documentation/Conformance/Extended/` name a task (`BL-`) ... BL-2373 to BL-2387 file one matrix each (checked 2026-12-04)". BL-2373 to BL-2387 are all Done (archived under `Tasks/Done/2026-12-06_1500/`). On 2026-12-10, `grep -n "BL-" Documentation/Conformance/Extended/*.md` finds 9 mentions in 6 matrices, and each is provenance naming a Done task, not a row waiting on work:
   - `Amqp1.md` line 51: "ADR-0107's BL-1884 amendment" (BL-1884 Done).
   - `Coap.md` line 89: "ADR-0097 amendment 4, BL-750" (Done); line 245: heading "Live client (BL-477 ...)" (Done).
   - `DnsQuery.md` line 129: "ADR-0092 amendment 2, BL-832" (Done).
   - `Kafka.md` lines 135 and 157: BL-948 and BL-949 (both Done), in prose.
   - `SocketIo.md` line 19: BL-762 (Done); line 109: heading "Live client (BL-456 ...)" (Done).
   - `WebTransport.md` line 101: heading "Live client (BL-462 ...)" (Done).
   No row in any extended matrix says `UNCOVERED` (the word appears only in the header paragraphs of `DnsQuery.md`, `McpServer.md`, `OciRegistry.md` and `WebTransport.md` that explain the marker).
2. **Milestone 6, "Status" bullet (lines 150 to 152)** says "`v0.1.16` the latest on 2026-12-03, and the pass-rate file's "Releases" table has rows for `0.1.0` to `0.1.2`". `git tag --list "v*"` shows `v0.1.17` (merge commit 2026-12-06) and `v0.1.18` (merge commit 2026-12-07) as well, and the Releases table has rows well past `0.1.2`. Note: on `factory/phase-1` that table currently ends at `0.1.16`, because `master` (which holds the `0.1.17` and `0.1.18` rows, as `git show v0.1.18:Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` shows) has not been merged back into the shift branch. Do not copy those rows by hand; this task does not touch the pass-rate file. Write the roadmap sentence so it stays true without a version list, for example that the table has the rows of every tagged release, which `release.yml` requires before it publishes one.
3. **Hosts track, "The `surl` command line as a .NET tool" bullet (lines 312 to 318)** says nuget.org lists `Surly.Surl.Console` 0.1.13 to 0.1.16 and `Surly.Surl.Api` and `Surly.Surl.Mcp` 0.1.12 to 0.1.16 "(checked 2026-12-04)", and that `v0.1.16` is the latest release. Re-check the listed versions from nuget.org's flat container index (`https://api.nuget.org/v3-flatcontainer/surly.surl.console/index.json`, and the same for `surly.surl.api` and `surly.surl.mcp`), and state what it lists with the new check date. If a version is not listed, say so rather than assuming it.

The "Later" section's sentence ("What is still open is listed in the milestone it belongs to, and the work itself is on the task board") stays true once item 1 is fixed; leave it.

No stand-in aspect: this is a prose correction in one planning document; no store, event stream, seed, reset or fault is involved.

## Acceptance criteria

- [x] The Extended servers track's "Status" bullet in `Documentation/Planning/Roadmap.md` no longer says "Not closed" or "295 rows"; it says the track is closed, that BL-2373 to BL-2387 are Done, and that the `BL-` IDs left in the extended matrices name Done tasks as provenance, with the date checked.
- [x] `grep -n "Not closed" Documentation/Planning/Roadmap.md` finds nothing.
- [x] Milestone 6's "Status" bullet names `v0.1.18` (2026-12-07) as the latest tag and no longer says the Releases table has rows for `0.1.0` to `0.1.2` only; what it says instead is true of `git show v0.1.18:Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md`.
- [x] The hosts track's ".NET tool" bullet states the versions nuget.org lists for `Surly.Surl.Console`, `Surly.Surl.Api` and `Surly.Surl.Mcp` as checked on the day the task runs, with that date, and names the latest release correctly.
- [x] No file other than `Documentation/Planning/Roadmap.md` (and this task file) is changed.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Roadmap states the extended track is closed and v0.1.18 is the latest release, nuget.org versions rechecked 2026-12-10
