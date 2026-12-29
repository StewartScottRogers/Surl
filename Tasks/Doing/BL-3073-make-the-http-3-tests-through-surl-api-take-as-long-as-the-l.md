---
id: BL-3073
title: Make the HTTP/3 tests through Surl.Api take as long as the library own HTTP/3 tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/MasqueProxyApiTests.cs, Protocols/Http/Surl.Http3.TestClient.UnitTests]
requirement: NFR-005
created: 2026-12-28
completed:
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

- [ ] The Notes say where the time goes, by measurement: which code, and whether it is computing or waiting.
- [ ] The cause is fixed where it is. If it is in a library, no byte on the wire changes and its coverage stays 100% line and branch.
- [ ] The three tests above assert what they did before; their times before and after, on two processors and on all, are in the Notes.
- [ ] Nothing in these tests' time limits ends a run that is only slow; a limit is there to end a hang.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
