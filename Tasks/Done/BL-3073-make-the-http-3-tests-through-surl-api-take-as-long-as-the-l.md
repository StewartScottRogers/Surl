---
id: BL-3073
title: Make the HTTP/3 tests through Surl.Api take as long as the library own HTTP/3 tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/MasqueProxyApiTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Http3.cs, Application/Surl.Api.UnitTests/SurlServerTests.WebSocketExtendedConnect.cs, Application/Surl.Api.UnitTests/StopsServerByMovingItsClock.cs, Protocols/Http/Surl.Http3.TestClient.UnitTests]
requirement: NFR-005
created: 2026-12-28
completed: 2026-12-28
---
# BL-3073 — Make the HTTP/3 tests through Surl.Api take as long as the library own HTTP/3 tests

## Goal

An HTTP/3 or MASQUE test that runs through `Surl.Api` finishes in about a second, so a busy machine cannot run it into its time limit.

## Context

CI run 52418339230, attempt 1, on `master` (`9cbfd1e7f`), Windows: both `MasqueProxyApiTests` were cancelled in `Http3TestQuicClient.UntilAsync` while waiting for the handshake. Their limit is 30 s; they ended after 48 s, so the machine was starved. The same code had passed for pull request 281.

Measured on 2026-12-28 on Stewart's machine, Debug build:

- `MasqueProxyApiTests`, with nothing else running: 5 s and 11 s on two processors (`DOTNET_PROCESSOR_COUNT=2`, two cores), 7 s and 12 s on all of them. They passed in 7 of 7 runs. `WebSocketExtendedConnectH3_AnExtendedConnectOnTheHttp3Listener_...` in the same project: 8 s.
- The tests of `Http3ConnectionServerTests`, with the same client: about 0.5 s each.
- The released 0.4.0-preview.38 binary with pinned upstream curl 8.21.0 over HTTP/3: 23 to 45 ms for a handshake. So this is not a delay a user sees, as far as that shows.

## Acceptance criteria

- [x] The Notes say where the time goes, by measurement: which code, and whether it is computing or waiting.
- [x] The cause is fixed where it is. If it is in a library, no byte on the wire changes and its coverage stays 100% line and branch.
- [x] The three tests above assert what they did before; their times before and after, on two processors and on all, are in the Notes.
- [x] Nothing in these tests' time limits ends a run that is only slow; a limit is there to end a hang.

## Notes

**Where the time went: waiting, in disposing each server, not in the handshake.** Debug build, two processors:

- Starting a server, the handshake and the request: 0.1 to 1 s together. In a timing test, the MASQUE proxy started in 610 to
  990 ms the first time and 90 to 130 ms after, and the outer handshake took 30 to 210 ms, with CPU time close to elapsed time.
- Disposing a server whose client had left its HTTP/3 connection open: 4.9 to 5.1 s, waiting. That is
  `ServingEngine.DefaultShutdownGracePeriod`: the connection is an exchange in flight. A test with two servers paid it twice.
- With the client sending `CONNECTION_CLOSE` first, disposing still took 3.1 s (94 ms of CPU): the QUIC draining period, three
  probe timeouts, which ADR-0196 ends only when the engine gives up at the end of the grace period.

Both waits are designed behaviour (ADR-0006, ADR-0196; RFC 9000 section 10.2), so no library changed and no byte changed.
The test client's polling and decoding cost nothing worth changing.

**Fix, in the tests.** Each server runs on a `ManualTimeProvider` (`SurlServerOptions.TimeProvider`), and
`StopsServerByMovingItsClock` moves that clock while disposing, so the grace period runs out at once. The assertions are
unchanged. The same applies to `StartAsync_Http3_AnswersAGet...`, the fourth test of this kind in the project.

**Times**, as reported by `dotnet test`, the three tests run together:

| Test | Before, 2 processors | Before, all | After, 2 processors (3 runs) | After, all (3 runs) |
| --- | --- | --- | --- | --- |
| `..._OutsideLoopback_IsRefused...` | 7 s | 5 s | 0.2 to 0.5 s | 0.9 to 1 s |
| `..._NestedInAConnectUdpTunnel...` | 15 s | 10 s | 1 to 2 s | 1 s |
| `WebSocketExtendedConnectH3_...` | 7 s | 5 s | 0.2 to 1 s | 0.9 to 1 s |

**Time limits.** The 30 s limits these tests reach (`Http3TestQuicClient`'s wait, `MasqueProxyApiTests`' event limit and the
patience of the other two) are now 2 minutes, below CI's 5 minute hang timeout.

The HTTP/3 tests of `Surl.Mcp.UnitTests` pay the same wait: filed as BL-3074.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The HTTP/3 tests through Surl.Api take about a second: the servers run on a manual clock, so disposing them waits out no real grace period.
