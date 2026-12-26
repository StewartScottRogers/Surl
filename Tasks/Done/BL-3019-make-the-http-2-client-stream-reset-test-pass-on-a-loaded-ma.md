---
id: BL-3019
title: Make the HTTP/2 client stream reset test pass on a loaded machine
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3019 — Make the HTTP/2 client stream reset test pass on a loaded machine

## Goal

`ServeAsync_ClientResetsTheStream_AbortsTheHandlersRead` passes however busy the machine is.

## Context

During BL-3016 on 2026-12-26 it failed once in a whole fast-suite run on a heavily loaded Windows machine (`Protocols/Http/Surl.Http2.UnitTests/Http2ExtendedConnectTests.cs`, line 169), and passed when its project and then the whole suite were run again. No C# had changed. The cause is not yet known.

## Acceptance criteria

- [x] The Notes say why the test can fail, from a run or a reading that shows it.
- [x] The test no longer depends on how quickly anything runs, and `Surl.Http2.UnitTests` passes.

## Notes

- Product defect in Surl.Http2, not a test defect. `Http2Stream.Reset()` cancelled the stream's token and only then
  marked the body ended early. The handler waiting in `ReadBodyAsync` is woken by the cancel on a thread pool thread,
  so it could run before the reader thread reached `Body.Abandon()`.
- Shown by forcing the ordering (`Thread.Sleep(200)` put temporarily between the two, then removed): the test failed on
  `Assert.IsTrue(handler.RequestEndedEarly)`. With that assertion removed it failed on the second one: the returned
  handler's stream still counted the request as arriving, so the server wrote `RST_STREAM` `NO_ERROR` in answer to the
  client's `RST_STREAM`, which RFC 9113 section 5.4.2 forbids.
- Fix: `Reset()` marks the body ended early, cancels the token, then wakes the body's reader, so a read holding the
  token still ends as cancelled.
- New test `ServeAsync_ClientResetsTheStream_HasTheBodyEndedEarlyByTheTimeTheTokenCancels` reads the body's state from a
  token registration, which runs inside the cancel: it failed before the fix with no forced delay. The original test is
  unchanged.
- `touches` gained `Surl.Http2.UnitLibrary`.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. A reset stream's body is marked ended early before its token is cancelled; regression test added
