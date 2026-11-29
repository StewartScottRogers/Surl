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
completed: 2026-11-29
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

- [x] The cause is named in Notes: which operation was still running and why it raised
      `InvalidOperationException`.
- [x] The test, run 200 times in a loop (`dotnet test --filter
      "FullyQualifiedName~APeeksReadFinishedWithBytesNobodyTook"` repeated, or an MSTest
      data-driven repeat), passes every time on Windows; the loop and its result are in Notes.
- [x] If the production code was wrong, a new test pins the fixed ordering.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- **Cause: the test raced; the production code is right for a peek.** The operation still running
  was the peek's one-byte read ahead (`StreamConnection.ReadAheadOnceAsync`). The test's
  `ScriptedStream.ReadAsync` released its `readReturned` semaphore *before* returning, so the test
  could call `UpgradeToTlsAsync` before the connection's read task had completed.
  `ThrowIfCannotUpgrade` then saw `inflightRead is { IsCompleted: false }` and threw
  `InvalidOperationException` ("A read or write is pending"). Reproduced on Windows with a temporary
  `Thread.Sleep(200)` after that release: the exact CI failure. The sleep was removed.
- A caller who upgrades after a peek gets that exception only when the peek timed out and its read
  is still waiting, which is the documented refusal
  (`UpgradeToTlsAsync_WhileAPeeksReadWaits_ThrowsInvalidOperationException`). The one production
  peek-then-upgrade caller, `NatsServerConnection`, upgrades only after a peek returned a byte.
- **Fix.** New internal `StreamConnection.ReadAheadCompletion` completes when the read ahead has
  finished, without taking its bytes; the test waits on it. Chosen over making the scripted stream
  complete the read inline, which would depend on how the runtime schedules continuations. No ADR:
  no behaviour changes.
- The test now also proves its name: the unread byte is the first byte of a real `SslStream`
  ClientHello and the handshake must complete. Before, a lone `x` then FIN threw
  `TlsHandshakeException` even if the `x` had been dropped.
- **Loop (2026-11-29, Windows):** `dotnet test Foundation/Surl.Networking.UnitTests --no-build
  --filter "FullyQualifiedName~APeeksReadFinishedWithBytesNobodyTook"` 200 times: 200 passed,
  0 failed.
- Criterion 3 does not apply: the production code was not wrong for the peek.
- Verify: build 0 warnings, `dotnet format --verify-no-changes` clean, fast tests all passed,
  `Surl.Networking.UnitTests` with `Integration` 589 passed, 2 skipped (Linux/macOS only).
- `/feature` stages: plan, test and implementation were done in the session (a test-race fix of a
  few lines); `code-reviewer` reviewed it (no Must fix; one wording point applied). Conformance was
  skipped: nothing user-visible.
- **Separate bug found, filed as BL-2260 (High):** an upgrade after a *cancelled peer-close watch*
  whose read is still waiting throws the same exception in production code. Confirmed with a
  temporary test, then removed.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The peek-unread-bytes TLS handshake test waits for the read to finish and passed 200 of 200 runs on Windows.
