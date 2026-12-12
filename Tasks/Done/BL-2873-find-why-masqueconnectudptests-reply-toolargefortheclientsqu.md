---
id: BL-2873
title: Find why MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule sometimes throws ArgumentOutOfRangeException in Http3TestQuicClient.ReadFrames, and fix it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Protocols/Http/Surl.Http3.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2873 — Find why MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule sometimes throws ArgumentOutOfRangeException in Http3TestQuicClient.ReadFrames, and fix it

## Goal

`MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule` passes every run, and the cause of its occasional `ArgumentOutOfRangeException` is named and fixed.

## Context

Seen by BL-2799 (2026-12-12, ae729f2aa): the test failed once with `ArgumentOutOfRangeException` thrown in `Http3TestQuicClient.ReadFrames`, then passed on every rerun. The exception is in the test's QUIC client, but the cause may be production code: a reply written in pieces, a capsule split across stream frames at a boundary the reader doesn't expect, or a race between the datagram path and the capsule path. Say which. A flaky test blocks the merge to `master` when CI hits it.

## Acceptance criteria

- [x] The cause is written in this task's Notes, naming the code and the timing or boundary that triggers it.
- [x] If the defect is in production code, it is fixed with a test that fails without the fix. If it is in the test client, the client reads frames correctly at every boundary, with a test that feeds it the triggering split.
- [x] The test passes 200 runs in a row (`dotnet test --filter` in a loop), and the whole Masque test project passes 20 runs in a row.
- [x] Every library changed measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.

## Notes

Cause (test client, not production): `Http3TestQuicClient.ReadFrames` (in `Surl.Http3.UnitTests`, linked into the Masque, WebTransport and Http tests) assumed every byte range it parsed held whole HTTP/3 frames. The 2000-byte reply is one DATA frame of about 2004 bytes, so it crosses several QUIC packets. `UntilAsync` takes the datagrams the server has sent so far and then calls `Response(0)`, which parses `StreamSent(0)`; when the poll lands between two packets, the DATA header says 2004 bytes but fewer arrived and `bytes.Slice(start, length)` throws `ArgumentOutOfRangeException`. Trigger: the polling thread running while the server is part-way through writing the reply (CPU load makes it likelier). Same shape as BL-2842's lossy client: a test reader assuming a complete body.

Fix: `ReadFrames` returns only whole frames and leaves an incomplete header or body out until it arrives, so the `Body.Count >= 2000` poll simply keeps waiting. Tests in `Surl.Http3.UnitTests/Http3TestQuicClientTests.cs` feed it the split deterministically (body cut short, length cut short, type cut short, zero-length frame); before the fix they threw `ArgumentOutOfRangeException` or looped to `OutOfMemoryException`. No production library changed, so no coverage figures apply; touches widened to the Http3 test project.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Repeat runs after the fix: the single test 200 of 200, the whole Masque project 18 of 20 (two other tests, `MasqueFaultTests.Connect_DropRule_ResetsTheRequestStreamRejectedAndAnswersNothing` and `ConnectIp_ErrorRule_AnswersTheChosenStatusAndRefusesTheTunnel`, asserted on server events published after the client saw the reply; their waits now include the events), then 25 of 25. Not reproduced before the fix by looping; the cause is by inspection and the split tests.
- 2026-12-12: Doing -> Done. ReadFrames in the Http3 test client now leaves out frames not yet fully arrived; Masque fault tests wait for their events
