---
id: BL-2149
title: Take a zero --max-line or --max-filesize as no limit in the Redis server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests]
requirement: NFR-014
created: 2026-11-28
completed: 2026-11-28
---
# BL-2149 — Take a zero --max-line or --max-filesize as no limit in the Redis server

## Goal

With `--max-line 0` or `--max-filesize 0` the `redis` and `rediss` server holds no limit of that kind, as ADR-0006 section 1 says ("0 means no limit"). This task changes nothing in `Documentation/Product/Requirements.md`; BL-2157 re-states NFR-014 to NFR-016.

## Context

Found while working BL-2120 (2026-11-28). In `Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary/RedisCommandReader.cs` the constructor takes the limits as given:

- `maxLineBytes = limits.MaxLineBytes`, and `ReadLineAsync` refuses `lineLength > maxLineBytes`, so 0 refuses every line.
- `maxBulkBytes = Math.Min(limits.MaxUploadBytes, Array.MaxLength - 2)`, so 0 refuses every non-empty bulk string.
- `maxCommandBytes = limits.MaxUploadBytes + CommandFramingAllowance`, so 0 holds a whole command to 65536 bytes, and a value near `long.MaxValue` overflows to a negative bound.

With no `--max-filesize` limit a bulk string is still bounded by what one array holds. The limits Redis puts on a client that has not logged in (`AppliesUnauthenticatedLimits`, ADR-0106 decision 6) stay as they are. Apply the same guard to any other use of these two limits in the project. Stand-in: a test that turns a limit off to push a large value through `surl` gets it stored; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test in `RedisCommandReaderTests` reads an inline command and a multibulk command with `MaxLineBytes` 0, each with a line longer than 8192 bytes.
- [x] A test in `RedisCommandReaderTests` reads, with `MaxUploadBytes` 0, a command whose one bulk string is longer than 65536 bytes.
- [x] A test in `RedisCommandReaderTests` reads a command with `MaxUploadBytes` `long.MaxValue`, so the whole-command bound does not overflow.
- [x] A test shows the unauthenticated bulk and multibulk bounds still refuse when both limits are 0.
- [x] The existing tests for non-zero limits still pass, `dotnet build Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests -warnaserror` is clean, and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Pipeline: the change is a few lines in one class, so the lane planned, wrote the failing tests, implemented
  and documented it itself, and delegated only the review to `code-reviewer`. No conformance stage: `redis` is an
  extended server (ADR-0083) that upstream curl cannot speak. No ADR: ADR-0006 section 1 and ADR-0106 decision 6
  already decide the behaviour.
- `RedisCommandReader` is the project's only user of the two limits. 0 becomes no bound; a bulk string stays
  within `Array.MaxLength - 2`, a line within `Array.MaxLength` (a longer one is refused as too long), and the
  whole-command bound saturates at `long.MaxValue`.
- First criterion: a valid `*` or `$` line cannot be much over 20 bytes, so the multibulk command's long "line"
  is its 9000-byte bulk string followed by CR LF; the inline command is one line over 8192 bytes.
- Review found that with `--max-line 0` a line with no LF was buffered past `--max-filesize` plus 64 KiB (to
  about 2 GiB, before a login too). The whole-command bound now applies while a line is still waiting for its LF.
- Review found that a declared bulk length allocated its whole size before any payload arrived (about 2 GiB with
  `--max-filesize 0`). The read buffer now grows only when full, so it follows the bytes received.
- Left as the task says: the limits before a login are unchanged, so with both limits explicitly 0 an inline
  command before a login is bounded by one array and `--head-timeout`. The keyspace's `-OOM` check still runs
  before a growing command, as before this task; no follow-up filed for either.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The redis and rediss server takes --max-line 0 and --max-filesize 0 as no limit, keeps its pre-login bounds, and buffers only bytes received.
