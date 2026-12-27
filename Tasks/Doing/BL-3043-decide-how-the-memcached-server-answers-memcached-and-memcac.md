---
id: BL-3043
title: Decide how the memcached server answers memcached and memcacheds
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/Memcached.md, Documentation/Product/Requirements.md]
requirement: FR-105
created: 2026-12-27
completed:
---
# BL-3043 — Decide how the memcached server answers memcached and memcacheds

## Goal

An ADR decides how `surl memcached://` and `memcacheds://` serve a stand-in cache, and a requirement matrix traces each decision to the task that builds it.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow ADR-0106 (the Redis server), ADR-0158 (seeding, reset, snapshot and observation of its keys), ADR-0083 (extended servers), ADR-0100 (shared stores) and ADR-0232 (a scheme asked for before the port has it).
- Decide what the spec leaves open: the limits (ADR-0006), above all how much memory items may take when nothing is evicted, and what a client is answered at that limit; how a line with no end is bounded; what `verbosity` and the `stats` arguments answer; what an exchange and an item change publish on the event stream; how a login's bytes are redacted from the log and the event stream; and the `--fault` stages and commands.
- Decide how a test seeds, reads, lists, resets, snapshots and restores items through `Surl.Api`, `Surl.Mcp` and the control endpoint, growing the existing key surface and never repurposing it. Items are apart from the Redis keys, and Redis keys keep their current answers.
- Decide which two client libraries that are not ours, such as pymemcache and libmemcached, are used as live clients in `Integration` tests and on which CI runner. No package joins the solution and no Python is committed; say how the clients are installed and run within those rules, or choose others.
- Work through every case in the spec. Where `protocol.txt` or memcached's source disagrees with it, or it leaves a gap, write the question in the Notes for the coordinator to send.

## Acceptance criteria

- [ ] `ADR-0234` exists, marked "Decided by Claude under Stewart's delegation", answers every point in the Context, and is listed in the folder's `README.md`.
- [ ] `Documentation/Conformance/Extended/Memcached.md` lists the server-side requirements and cases M1 to M17, L1 to L4 and R1 to R14, each "covered by" a named task or "n/a: <reason>".
- [ ] `Documentation/Product/Requirements.md` has FR-105 for the memcached server, written as intent until it is built.
- [ ] Any question about the spec is written in the Notes for the coordinator to send to Surly.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
