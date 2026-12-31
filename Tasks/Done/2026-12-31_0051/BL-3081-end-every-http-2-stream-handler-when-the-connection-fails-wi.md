---
id: BL-3081
title: End every HTTP/2 stream handler when the connection fails with an IOException
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3081 — End every HTTP/2 stream handler when the connection fails with an IOException

## Goal

An HTTP/2 connection that fails with an `IOException` ends every stream handler, as a cancelled one does.

## Context

`Http2ConnectionServer.ServeAsync` catches only `OperationCanceledException`. An `IOException` from the frame reader, or
from writing a `PING` or `SETTINGS` reply, skips `EndAsync`: bodies are not abandoned, `connectionEnd` is not cancelled,
send windows are not stopped and `answering` is not awaited. A `PUT` whose client resets half way leaves its upload
session and temporary file open, and no deadline can wake it (`ExchangeDeadlines.Dispose` does not cancel). The
connection slot is released, so `--max-connections` never bounds it. Found by an audit on 2026-12-30; not yet reproduced.
Check the other hosts of `Http2ConnectionServer`, the proxy's origin tunnels included, and file anything left over.

## Acceptance criteria

- [x] A test whose fake connection's read throws `IOException` half way through an upload sees the handler end and the body abandoned.
- [x] A test covers an `IOException` from writing a reply frame.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Http2.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

`ServeAsync` now cuts every stream off on an `IOException` (`Stream.Reset`, `connectionEnd` cancelled, `answering` awaited) and rethrows.
Other hosts need no change, except that the HTTPS proxy's handler waits on its origin with the exchange token: filed as BL-3091.
The test connection `ResetOnTheGoAwayConnection` is renamed `ResetAfterWritesConnection`.
Surl.Http2.UnitLibrary measured 100% line and branch, 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. An HTTP/2 connection that fails with an IOException now ends and awaits every stream handler
