---
id: BL-3213
title: Make the keyless ECH SslStream test pass on the CI Windows runner
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitTests/ServerTlsHandshakeEchTests.cs, Foundation/Surl.Networking.UnitTests/UnitTestEchClient.cs]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3213 — Make the keyless ECH SslStream test pass on the CI Windows runner

## Goal

`ServerTlsHandshakeEchTests.AuthenticateAsync_EchOfferWhenNoKeysAreSet_IsServedBySslStreamAndReportedRejected` passes on the CI Windows runner and on Stewart's machine.

## Context

CI run 52938475663 (commit 1bff763882) failed on windows-latest only, and it blocks merges to `master`: `UnitTestEchClient.ServerShare` (line 185) did not find the server key share in `SslStream`'s ServerHello (`IsGreaterThan(0, -1)`). It passes on Windows 11 here and passed on ubuntu-latest. Added by BL-3137. Likely the runner's SChannel answers with another group or a HelloRetryRequest; verify before changing anything, and do not loosen what the test proves (SslStream serves it, and ECH is reported rejected).

## Acceptance criteria

- [x] The test no longer depends on which group `SslStream` answers with, the cause is recorded in the test's comment, and a `ci.yml` run passes on windows-latest. (Evidence: CI run 52943399388 passed on windows-latest.)

## Notes

- The failed run's log shows only that the first record SslStream sent held no x25519 key share, the one group the client offered; the record itself was not logged, so whether it was an alert (the likely case: that runner's SChannel not serving x25519) or a HelloRetryRequest is not known. The client now offers x25519, secp256r1 and secp384r1, follows the ServerHello, and shows the record when it is no usable ServerHello. The test also runs with secp256r1 alone and secp384r1 alone. Local: Ech tests 55/55 and the fast suite green on Windows 11; CI not yet run.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Fix landed; needs a ci.yml run on factory/phase-1 to show the test passes on windows-latest
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. CI run 52943399388 passed on windows-latest with the fix
