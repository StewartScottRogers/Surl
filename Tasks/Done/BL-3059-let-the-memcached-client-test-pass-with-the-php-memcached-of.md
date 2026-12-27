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
completed: 2026-12-27
---
# BL-3059 — Let the memcached client test pass with the php-memcached of the release runners

## Goal

`MemcachedClientsMeetSurlTests` passes, or is inconclusive for a stated reason, on the release workflow's Linux runners, so that it cannot stop a release.

## Context

- Trial release run 52151691234 (pull request 274): on `linux-x64` (ubuntu-22.04) and `linux-arm64` (ubuntu-22.04-arm) `Libmemcached_LogsInAndUsesTheCache` over TCP failed. PHP ended with "Memcached::cas(): Argument #4 ($expiration) must be of type int, int given". Every other conformance test passed.
- Those images carry php-memcached 3.1.5. `ci.yml` runs on ubuntu-latest and had 3.4.0 (BL-3049), where the same program passes.
- The message contradicts itself, so the fault looks like that of the client library's build, not of `surl`; nothing had been sent for `cas` yet. Show it from the library's source or by a run; do not assume it.

## Acceptance criteria

- [x] The Notes say why php-memcached 3.1.5 refuses the call, with the evidence.
- [x] The test drives the same steps on both versions, `cas` and the refused second `cas` included. If a version cannot do `cas` at all, only that version is inconclusive, and the reason is printed.
- [x] A run on ubuntu-22.04 and one on ubuntu-latest are named, with the result of each memcached client test as the log shows it.
- [x] ADR-0234 says which client versions the test has run against.

## Notes

- **Why 3.1.5 refuses the call.** The Ubuntu 22.04 package `3.1.5+2.2.0-14.1` carries Debian's patch `0002-generate-arginfo-from-stub-for-PHP-7-and-8`, which removes the last `Z_PARAM_LONG(ignored)` from `php_memc_cas_impl` and leaves `ZEND_PARSE_PARAMETERS_START(3, 5)` (read in the package's `debian.tar.xz`, against upstream's `php_memcached.c` at `v3.1.5`). PHP 8.1's `ZEND_PARSE_PARAMETERS_END_EX` has `ZEND_ASSERT(_i == _max_num_args ...)`, which `zend_portability.h` compiles to `__builtin_unreachable()` in a release build, so a call that passes the expiration is undefined behaviour and ends in the type error. That last step is read from the source; no disassembly was made.
- **By a run** (CI run 52159655005, ubuntu-22.04): `cas($t, "k", "b")` returned `true`; with a fourth argument `0` or `3600`, or a fifth, and `casByKey` with its expiration, each threw the `TypeError`; `set`, `touch` and `replace` with an expiration worked. On ubuntu-latest (3.4.0) every four-argument call returned `true`. The other causes tried, a token of another type and `call_user_func_array`, made no difference.
- **Fix.** The PHP program calls `cas` without an expiration on every version, then `touch('greeting', 3600)`. The test's outside check of the stored expiry now depends on `touch` for libmemcached, and still on `cas` for `Cache::Memcached::Fast`.
- **CI run 52160648091** (`factory/bl-3059-work`, CI narrowed by a `TEMPORARY` commit that stays on that branch), the same on `ubuntu-22.04` and `ubuntu-latest`, each over `memcached, TCP` and `memcacheds, TLS through stunnel4`: `Libmemcached_LogsInAndUsesTheCache` Passed, Passed; `CacheMemcachedFast_LogsInAndUsesTheCache` Passed, Passed; `Libmemcached_WithAWrongPassword` Passed, Passed; `CacheMemcachedFast_WithAWrongPassword` Passed, Passed. 8 tests, 8 passed on each.
- Not run: `ubuntu-22.04-arm` (the release workflow's `linux-arm64`), whose failed log showed the same error, and `release.yml`.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The memcached client tests pass with php-memcached 3.1.5 and 3.4.0: cas is called without its expiration and touch gives the item its hour.
