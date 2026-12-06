---
id: BL-2419
title: Add the Redis RESET returns-to-database-zero test
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests, Documentation/Conformance/Extended/Redis.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2419 — Add the Redis RESET returns-to-database-zero test

## Goal

Redis:RESET-1's "selects 0" is asserted by a test.

## Context

Found by the matrix-assertion audit of 2026-12-05. `RedisConnectionCommandsTests.cs:269-283` runs `SELECT 3` then `RESET` and asserts `+RESET`, NOAUTH after logout and a null `CLIENT GETNAME`, but never reads a key afterwards. Rules: add tests only and change no production code; if the new test fails, leave it out, change neither code nor row, and file a task naming the failure.

Add `ServeAsync_Reset_ReturnsToDatabaseZero`: `SET k v` in database 0, `SELECT 3`, `RESET`, (log in again if needed), `GET k` returns `v`; and a key set only in database 3 is not seen after `RESET`.

## Acceptance criteria

- [x] The test exists, passes and is cited in Redis:RESET-1.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. ServeAsync_Reset_ReturnsToDatabaseZero asserts RESET selects database 0; cited in Redis:RESET-1
