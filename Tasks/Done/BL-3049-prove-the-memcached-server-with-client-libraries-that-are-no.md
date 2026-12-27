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
completed: 2026-12-27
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

- [x] `Integration` tests run both client libraries through store, read, several keys in one read, cas, counters, expiry and a login, over TCP and over TLS where the client supports it. The CI run and each outcome are named in the Notes.
- [x] `Documentation/Conformance/Extended/Memcached.md` names the test that proves each row, and FR-105 and the product overview say what is built.
- [x] The wiki has the stand-in page, and its commands were run as written.

## Notes

- 2026-12-27 (BL-3043): the clients, packages, runner, commands and the `stunnel4` TLS leg are ADR-0234 decision 13. No script file is committed: each program is a C# string in the test file. The install was not run.
- 2026-12-27: `README.md` (line 80) and `Product-Overview.md` (line 113) say there are 19 extended libraries or servers; there are 23 `Surl.Extended.Protocol.*.UnitLibrary` projects. Correct both while documenting. FR-056's 19 counts the Curl port's own protocols and may be right: check it before changing it.
- 2026-12-27: the spec is at version 4 (Surly commit 305f699db). Use the newest version when this task starts.
- 2026-12-27 (BL-3049), CI: run 52143062843 on `factory/bl-3049-work`, job "Build and test (ubuntu-latest)", step "Memcached client tests": 8 passed, 0 skipped. libmemcached 1.1.4 (php-memcached 3.4.0) and `Cache::Memcached::Fast` 0.28 (Perl 5.40.1) each passed over TCP and over TLS through `stunnel4`, both the full round (login, read a seed, store, read, several keys, cas and a stale cas, incr, decr, touch and set with a past time, version 1.6.39) and the wrong password. Cost to the job: the install step 5 s (3 s before, run 52057645933) and the test step 3 s.
- 2026-12-27 (BL-3049), for Surly: neither client showed a behaviour the spec does not state, and no server code changed. The first run (52140788168) failed only on the test's own wrong assertion that `Surl.Api`'s exchange record masks the password; it keeps the wire bytes (ADR-0182 decision 4), so ADR-0234 amendment 3 and matrix row D6-1 now say the mask is the logs'.
- 2026-12-27 (BL-3049): spec version 4 (Surly 305f699db) was the newest. The wiki page's PowerShell blocks were run as written on Windows against a published `surl` and printed what the page shows; its C# is `StandInMemcachedRecipeTests`. Extended libraries are 23: `README.md` and `Product-Overview.md` corrected, with table rows for MASQUE and WireGuard. FR-056's 19 is right: the four others have requirements of their own.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. libmemcached and Cache::Memcached::Fast work against the memcached server over TCP and TLS in CI, and the stand-in page shows how a test uses it.
