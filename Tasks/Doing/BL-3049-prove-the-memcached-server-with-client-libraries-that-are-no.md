---
id: BL-3049
title: Prove the memcached server with client libraries that are not ours, and document it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3048]
touches: [Conformance/Surl.Conformance.UnitTests/MemcachedClientsMeetSurlTests.cs, .github/workflows/ci.yml, Documentation/Conformance/Extended/Memcached.md, Documentation/Product, Documentation/Wiki, README.md]
requirement: FR-105
created: 2026-12-27
completed:
---
# BL-3049 — Prove the memcached server with client libraries that are not ours, and document it

## Goal

Two memcached client libraries that are not ours work against `surl`, with and without a login, and a page shows how a test uses the server as a stand-in.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- ADR-0234 decides the clients, how they are installed on the runner, and which runner. A machine without them reports the tests as inconclusive, never as passed.
- If a client shows something the spec does not say, the real behaviour of memcached 1.6.39 decides; write the difference in the Notes for the coordinator to send to Surly.
- The stand-in page shows a program that caches in memcached and a test that seeds and reads the items from outside.

## Acceptance criteria

- [ ] `Integration` tests run both client libraries through store, read, several keys in one read, cas, counters, expiry and a login, over TCP and over TLS where the client supports it. The CI run and each outcome are named in the Notes.
- [ ] `Documentation/Conformance/Extended/Memcached.md` names the test that proves each row, and FR-105 and the product overview say what is built.
- [ ] The wiki has the stand-in page, and its commands were run as written.

## Notes

- 2026-12-27 (BL-3043): the clients, packages, runner, commands and the `stunnel4` TLS leg are ADR-0234 decision 13. No script file is committed: each program is a C# string in the test file. The install was not run.
- 2026-12-27: `README.md` (line 80) and `Product-Overview.md` (line 113) say there are 19 extended libraries or servers; there are 23 `Surl.Extended.Protocol.*.UnitLibrary` projects. Correct both while documenting. FR-056's 19 counts the Curl port's own protocols and may be right: check it before changing it.
- 2026-12-27: the spec is at version 4 (Surly commit 305f699db). Use the newest version when this task starts.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
