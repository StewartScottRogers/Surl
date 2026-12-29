---
id: BL-3076
title: Read the HTTP/3 test client on one thread at a time in the close note test
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http3.UnitTests/Http3ConnectionServerTests.cs]
requirement: NFR-005
created: 2026-12-28
completed: 2026-12-28
---
# BL-3076 — Read the HTTP/3 test client on one thread at a time in the close note test

## Goal

`ServeAsync_ConnectionErrorOnALiveConnection_NotesTheCloseOnceItIsSent` never fails by chance.

## Context

It failed once in a BL-3075 run with "Collection was modified". Its log callback reads the test client on the server's thread while the test polls the same client on its own, and the client is not made for two threads. The test is BL-3060's.

## Acceptance criteria

- [x] The test does not touch the client between sending the request and the note, and asserts what it did before.
- [x] No other test has a note callback that reads the client while the test does.

## Notes

- The callback now completes a `TaskCompletionSource` the test waits for, as the GOAWAY note test above it already did. The other uses of `UnitTestCallbackExchangeLog` in `Surl.Http3.UnitTests` have empty callbacks.
- The chance failure was not reproduced; the cause was read from the code. After the change the class passed six times in a row.
- Whole solution on Windows: 0 warnings; 109 projects, 41,670 passed, 0 failed, 13 skipped.
## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The test waits for the note before it reads the client; whole fast suite green.
