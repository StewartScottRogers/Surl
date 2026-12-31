---
id: BL-3216
title: Find why the HTTP/3 GET comparison once reported a Surl defect
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Quic.UnitLibrary]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3216 — Find why the HTTP/3 GET comparison once reported a Surl defect

## Goal

`GetWithHttp3_File_IsServedOverHttp3NotTheTcpFallback` passes every time, or the cause of its failure is recorded and fixed.

## Context

Seen once on win-x64 while working BL-3214 (2026-12-31): a "Surl defect" verdict (exit 0, 17 bytes out), then passes on the next runs. It may be a real intermittent defect in `surl`'s HTTP/3. Judge with pinned upstream curl only; the Curl port is never evidence (ADR-0089).

## Acceptance criteria

- [x] The cause is recorded in Notes and the test passes 100 runs in a row, without weakening what it asserts.

## Notes

Cause: a test race, not a `surl` defect. With `--http3` upstream curl starts a TCP attempt 200 ms (default
happy-eyeballs timeout) after the QUIC one. The mirrored test has passed `--happy-eyeballs-timeout-ms 30000`
since BL-1106; this Phase 7 copy did not. The verdict seen (exit 0, 17 bytes) is the 16-byte body plus one
`%{http_version}` digit other than `3`: HTTP/2 won.

Evidence (win-x64, static-curl 8.21.0 `589C8E4D...`, in-process `surl`, Debug build):
- 100 runs of `--http3` without the option: 99 answered `3`, one `2`. The first, cold handshake took 140 ms.
- 600 runs of `--http3-only -v --trace-time --trace-config all`: all `3`; cold `time_appconnect` 151 ms, warm
  about 20 ms; one run took 201 ms, of which curl spent 192 ms between opening its UDP socket and sending its
  first packet (its own TLS set-up), and `surl` completed the handshake within 10 ms. So the budget is spent
  by the client's set-up and a cold test host, neither of which `surl`'s HTTP/3 can fix.

Fix: the Phase 7 test passes the same long timeout to both clients. HTTP/3 is still asserted (digit `3`): a QUIC
attempt that fails still falls back and fails the test. With the option it passed 112 runs in a row.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. The Phase 7 --http3 GET gives both clients the mirrored test's long happy-eyeballs timeout, so TCP no longer beats QUIC; not a surl defect
