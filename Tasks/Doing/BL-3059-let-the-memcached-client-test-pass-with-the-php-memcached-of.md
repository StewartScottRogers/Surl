---
id: BL-3059
title: Let the memcached client test pass with the php-memcached of the release runners
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/MemcachedClientsMeetSurlTests.cs, Documentation/Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md]
requirement: FR-105
created: 2026-12-27
completed:
---
# BL-3059 — Let the memcached client test pass with the php-memcached of the release runners

## Goal

`MemcachedClientsMeetSurlTests` passes, or is inconclusive for a stated reason, on the release workflow's Linux runners, so that it cannot stop a release.

## Context

- Trial release run 52151691234 (pull request 274): on `linux-x64` (ubuntu-22.04) and `linux-arm64` (ubuntu-22.04-arm) `Libmemcached_LogsInAndUsesTheCache` over TCP failed. PHP ended with "Memcached::cas(): Argument #4 ($expiration) must be of type int, int given". Every other conformance test passed.
- Those images carry php-memcached 3.1.5. `ci.yml` runs on ubuntu-latest and had 3.4.0 (BL-3049), where the same program passes.
- The message contradicts itself, so the fault looks like that of the client library's build, not of `surl`; nothing had been sent for `cas` yet. Show it from the library's source or by a run; do not assume it.

## Acceptance criteria

- [ ] The Notes say why php-memcached 3.1.5 refuses the call, with the evidence.
- [ ] The test drives the same steps on both versions, `cas` and the refused second `cas` included. If a version cannot do `cas` at all, only that version is inconclusive, and the reason is printed.
- [ ] A run on ubuntu-22.04 and one on ubuntu-latest are named, with the result of each memcached client test as the log shows it.
- [ ] ADR-0234 says which client versions the test has run against.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
