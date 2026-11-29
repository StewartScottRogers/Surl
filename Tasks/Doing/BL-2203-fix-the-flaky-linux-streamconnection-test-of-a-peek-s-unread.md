---
id: BL-2203
title: Fix the flaky Linux StreamConnection test of a peek's unread bytes handed to the TLS handshake
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2203 — Fix the flaky Linux StreamConnection test of a peek's unread bytes handed to the TLS handshake

## Goal

`UpgradeToTlsAsync_APeeksReadFinishedWithBytesNobodyTook_HandsThemToTheHandshake` passes on
every run, on Windows, Linux and macOS.

## Context

`Foundation/Surl.Networking.UnitTests/StreamConnectionWatchTests.cs` (near line 204; added by
`cccfd5e68`, BL-1530, 2026-11-21). On 2026-11-28 it failed once on `ubuntu-latest` in the CI of
the frozen merge PR #164 (run 46193354700, job 141128981673): "Expected exception of exact type
TlsHandshakeException but caught InvalidOperationException", at
`Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => connection.UpgradeToTlsAsync(...))`.
A rerun of the same commit passed, and Windows and macOS passed both times. A red Linux job
blocks the dark factory's merge to master, so a flake holds back every shift.

The `InvalidOperationException` suggests `UpgradeToTlsAsync` sometimes runs while the peer-close
watch's read-ahead is still in flight, rather than after it finished, so the test (or
`StreamConnection`) relies on an ordering it does not wait for. Find whether the test or the
production code is wrong: if the production code can throw `InvalidOperationException` to a
caller who upgraded after a peek, fix the code; if only the test races, make it wait for the
read to finish through the seam, not a delay. Time comes from the injected `TimeProvider`.

## Acceptance criteria

- [ ] The cause is named in Notes: which operation was still running and why it raised
      `InvalidOperationException`.
- [ ] The test, run 200 times in a loop (`dotnet test --filter
      "FullyQualifiedName~APeeksReadFinishedWithBytesNobodyTook"` repeated, or an MSTest
      data-driven repeat), passes every time on Windows; the loop and its result are in Notes.
- [ ] If the production code was wrong, a new test pins the fixed ordering.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
