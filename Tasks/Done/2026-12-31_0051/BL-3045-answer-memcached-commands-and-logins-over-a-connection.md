---
id: BL-3045
title: Answer memcached commands and logins over a connection
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3044]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitTests]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3045 — Answer memcached commands and logins over a connection

## Goal

A connection server answers every command and login in the spec, byte for byte, over the listener seam.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- The seam is `IConnectionProtocolServer`, over fakes in the tests, as `RedisServer` uses it.
- A client must log in unless anonymous use is allowed. Before that, any `set` is a login and every other line gets `CLIENT_ERROR unauthenticated`. Over a plain connection even a right password is refused unless plaintext login is allowed.
- Where login is not needed, a right login under the key `auth` is answered `STORED` and stored nowhere (R14, L4).
- No password reaches the log or the event stream at any level.
- Faults: `error`, `out-of-space` and `refuse-login` answer the spec's lines; `delay` and `drop` work as for the other protocols.

## Acceptance criteria

- [x] One test replays M1 to M17 in order on one empty cache with the spec's exact bytes, and tests replay L1 to L4 and R1 to R14.
- [x] Tests cover `version`, every `stats` line the spec names, `verbosity`, `quit`, and `ERROR` for a meta command with the connection still open.
- [x] Tests cover each fault, the idle timeout, the limits of ADR-0234, and a login's password absent from the log and the event stream.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Memcached.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- 2026-12-27 (BL-3043): build to ADR-0234 decisions 4 to 7, 9 and 10. The server takes `MemcachedServerOptions.AllowsAnonymous` and a second `IAuthenticationPolicy` (anonymous off, plain text allowed, no fault plan) that judges the optional login under key `auth`; it implements `IExchangeBytesRedactingServer` (decision 6) and `IConnectionRefusalWriter`. `stats` answers `pid` 1. R14 is tested with `--allow-plaintext-auth` (plaintext allowed).
- 2026-12-27: Built `MemcachedServer` to ADR-0234 and its Amendment 1 (spec version 2, sent by the coordinator: a login uses the first two words, R14 needs plain text allowed or TLS, R15 to R19). Composition (BL-3047) gives it `MemcachedServerOptions { AllowsAnonymous, AllowsPlaintextAuth }`, the login policy, a second policy (anonymous off, plain text allowed, no fault plan), one `MemcachedItems` and a `TimeProvider`; it must also add `memcacheds` to `TlsSchemes` and `FaultReplyShapes` rows. BL-3046 can name keys with `MemcachedKeyNames.Of`. Coverage 100% line and branch, 0 failing members.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. MemcachedServer answers every command and login of the spec (version 2) over a connection; nothing registers it yet.
