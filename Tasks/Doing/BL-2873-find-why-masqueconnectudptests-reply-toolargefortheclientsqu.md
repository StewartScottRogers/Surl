---
id: BL-2873
title: Find why MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule sometimes throws ArgumentOutOfRangeException in Http3TestQuicClient.ReadFrames, and fix it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-12
completed:
---
# BL-2873 — Find why MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule sometimes throws ArgumentOutOfRangeException in Http3TestQuicClient.ReadFrames, and fix it

## Goal

`MasqueConnectUdpTests.Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule` passes every run, and the cause of its occasional `ArgumentOutOfRangeException` is named and fixed.

## Context

Seen by BL-2799 (2026-12-12, ae729f2aa): the test failed once with `ArgumentOutOfRangeException` thrown in `Http3TestQuicClient.ReadFrames`, then passed on every rerun. The exception is in the test's QUIC client, but the cause may be production code: a reply written in pieces, a capsule split across stream frames at a boundary the reader doesn't expect, or a race between the datagram path and the capsule path. Say which. A flaky test blocks the merge to `master` when CI hits it.

## Acceptance criteria

- [ ] The cause is written in this task's Notes, naming the code and the timing or boundary that triggers it.
- [ ] If the defect is in production code, it is fixed with a test that fails without the fix. If it is in the test client, the client reads frames correctly at every boundary, with a test that feeds it the triggering split.
- [ ] The test passes 200 runs in a row (`dotnet test --filter` in a loop), and the whole Masque test project passes 20 runs in a row.
- [ ] Every library changed measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
